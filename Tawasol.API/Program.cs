using System.Data;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Coravel;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.MSSqlServer;
using Tawasol.API.Cors;
using Tawasol.API.Endpoints;
using Tawasol.API.Health;
using Tawasol.API.Middleware;
using Tawasol.API.RateLimiting;
using Tawasol.Application;
using Tawasol.Application.BackgroundJobs;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure;
using Tawasol.Infrastructure.Hubs;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Logging (Serilog)
var errorLogOptions = builder.Configuration
    .GetSection(Tawasol.Application.Common.Settings.ErrorLogOptions.SectionName)
    .Get<Tawasol.Application.Common.Settings.ErrorLogOptions>()
    ?? new Tawasol.Application.Common.Settings.ErrorLogOptions();

builder.Services.Configure<Tawasol.Application.Common.Settings.ErrorLogOptions>(
    builder.Configuration.GetSection(Tawasol.Application.Common.Settings.ErrorLogOptions.SectionName));

var loggerConfiguration = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    // اللوج مقري: سطور ASP.NET الداخلية وEF Core وSignalR بتتخفي،
    // وبيفضل سطر واحد لكل طلب (RequestLoggingMiddleware) وأحداث
    // الشغل المهمة وبث SignalR الفعلي والاستعلام البطيء أو الفاشل.
    // الـoverrides هنا في الكود مش في appsettings بس، عشان أي إعداد
    // بيئة على السيرفر ما يرجعش الزحمة من غير ما نحس.
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore.SignalR", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore.Http.Connections", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("Logs/tawasol_log.txt", rollingInterval: RollingInterval.Day);

// سجل الأخطاء في قاعدة البيانات: أخطاء بس (Error)، والـstack والنص الحر بيروحوا للملف والكونسول
var errorLogConnection = builder.Configuration.GetConnectionString("DefaultConnection");
if (errorLogOptions.Enabled && !string.IsNullOrWhiteSpace(errorLogConnection))
{
    loggerConfiguration.WriteTo.MSSqlServer(
        connectionString: errorLogConnection,
        sinkOptions: new MSSqlServerSinkOptions
        {
            TableName = errorLogOptions.TableName,
            AutoCreateSqlTable = true,
            BatchPostingLimit = 50,
            BatchPeriod = TimeSpan.FromSeconds(5)
        },
        restrictedToMinimumLevel: LogEventLevel.Error,
        columnOptions: BuildErrorLogColumns());
}

Log.Logger = loggerConfiguration.CreateLogger();

builder.Host.UseSerilog();

builder.Services.AddAntiforgery();

// 2. Service Registration
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Tawasol API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// Firebase: يتحقق عند التشغيل من ProjectId وحساب الخدمة، ويوقف التطبيق برسالة تسمي الناقص بالضبط
FirebaseSetup.Initialize(builder.Configuration);

// Layer-specific registrations
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Delivery location verification settings (Delivery:LocationVerification)
builder.Services.Configure<LocationVerificationOptions>(builder.Configuration.GetSection(LocationVerificationOptions.SectionName));

// الحذف النهائي للحالات (DangerousOperations:CaseDeletion): مقفول افتراضياً، والتطوير بيفتحه
builder.Services.Configure<CaseDeletionOptions>(builder.Configuration.GetSection(CaseDeletionOptions.SectionName));
builder.Services.Configure<UserDeletionOptions>(builder.Configuration.GetSection(UserDeletionOptions.SectionName));
// إيصال التعهد: مقفول افتراضياً، وبيتفتح من إعداد لما الموبايل الجديد ينزل
builder.Services.Configure<DonationOptions>(builder.Configuration.GetSection(DonationOptions.SectionName));

// حدود رفع الملفات (Uploads): أرقام واحدة للصور والملفات، وأي قيمة غلط توقف التطبيق عند البدء
builder.Services.AddOptions<UploadsOptions>()
    .Bind(builder.Configuration.GetSection(UploadsOptions.SectionName))
    .Validate(o => o.ImageTargetBytes > 0, "Uploads:ImageTargetBytes لازم يكون أكبر من صفر.")
    .Validate(o => o.ImageMaxBytes > 0, "Uploads:ImageMaxBytes لازم يكون أكبر من صفر.")
    .Validate(o => o.DocumentMaxBytes > 0, "Uploads:DocumentMaxBytes لازم يكون أكبر من صفر.")
    .Validate(o => o.MaxFilesPerRequest > 0, "Uploads:MaxFilesPerRequest لازم يكون أكبر من صفر.")
    .Validate(o => o.ImageTargetBytes <= o.ImageMaxBytes,
        "Uploads:ImageTargetBytes لازم يكون أصغر من أو يساوي Uploads:ImageMaxBytes.")
    .Validate(o => o.ImageMaxBytes <= UploadsOptions.AbsoluteMaxBytes,
        "Uploads:ImageMaxBytes أكبر من الحد المعقول (50 ميجا).")
    .Validate(o => o.DocumentMaxBytes <= UploadsOptions.AbsoluteMaxBytes,
        "Uploads:DocumentMaxBytes أكبر من الحد المعقول (50 ميجا).")
    .ValidateOnStart();

// Auth Registration
// سر JWT لا يُحفظ في المستودع: يأتي من User Secrets (Development) أو متغير البيئة Jwt__Secret
var jwtSecret = builder.Configuration["Jwt:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Secret غير مضبوط أو أقصر من 32 حرفاً. اضبطه بـ dotnet user-secrets أو متغير البيئة Jwt__Secret.");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        RoleClaimType = ClaimTypes.Role,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
        ClockSkew = TimeSpan.Zero
    };

    // SignalR: عميل الـ WebSocket مش بيقدر يبعت Authorization header، فالتوكن بييجي في access_token للـ hub فقط
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) &&
                context.HttpContext.Request.Path.StartsWithSegments("/hubs/cases"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

// Rate Limiting
// حدود المسارات العامة بتتقري من الإعداد (RateLimiting) عشان تتظبط من غير إعادة بناء.
// الحساب لكل عميل على حدة: المستخدم المسجل بيتحسب بمعرّفه، والزائر بعنوان IP
// (الـForwardedHeaders فوق بتخلي العنوان هو عنوان الزائر الحقيقي ورا الوكيل).
var rateLimitWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:WindowSeconds") ?? 60;
var publicReadLimit = builder.Configuration.GetValue<int?>("RateLimiting:PublicRead:PermitLimit") ?? 90;
var publicMediaLimit = builder.Configuration.GetValue<int?>("RateLimiting:PublicMedia:PermitLimit") ?? 240;
var guestDonationLimit = builder.Configuration.GetValue<int?>("RateLimiting:GuestDonation:PermitLimit") ?? 5;
var guestDonationWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:GuestDonation:WindowSeconds") ?? 3600;
var guestHistoryLimit = builder.Configuration.GetValue<int?>("RateLimiting:GuestHistory:PermitLimit") ?? 60;
// «تابع تبرعك»: الكود قصير، فالحد هنا هو اللي بيمنع التخمين
var donationTrackLimit = builder.Configuration.GetValue<int?>("RateLimiting:DonationTrack:PermitLimit") ?? 20;
// رفع الإيصال بكود: نفس الحماية، وبنافذة ساعة لأن الملف ثقيل ومحدش بيرفع
// إيصالات كتير في الدقيقة
var donationReceiptLimit = builder.Configuration.GetValue<int?>("RateLimiting:DonationReceipt:PermitLimit") ?? 20;
var donationReceiptWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:DonationReceipt:WindowSeconds") ?? 3600;
// مسارات الدخول: حد منفصل لكل مسار، ومتقسم لكل عميل (العنوان + هاش رقم
// الهاتف أو رمز التجديد) مش عدّاد واحد لكل المستخدمين. التسجيل
// مباشر من غير OTP وبيروح طلب للحكيم، وحدّه بالساعة. مفيش طابور:
// الزيادة بتاخد 429 على طول.
var authLoginLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthLogin:PermitLimit") ?? 10;
var authLoginWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthLogin:WindowSeconds") ?? 300;
var authRegisterLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthRegister:PermitLimit") ?? 10;
var authRegisterWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthRegister:WindowSeconds") ?? 3600;
var authRefreshLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthRefresh:PermitLimit") ?? 30;
var authRefreshWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthRefresh:WindowSeconds") ?? 300;
// الخروج بقى بالإبطال بالرمز نفسه (من غير access صالح)، فتقسيمه
// زي التجديد: عنوان + هاش الرمز. الحد أعلى شوية لأن الخروج بيتكرر
// مع إعادة المحاولة عند الشبكات الواقعة.
var authLogoutLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthLogout:PermitLimit") ?? 60;
var authLogoutWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthLogout:WindowSeconds") ?? 300;
// تغيير كلمة السر: محاولات كلمة سر، فحدّه ضيق لكل مستخدم.
var authPasswordLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthPassword:PermitLimit") ?? 10;
var authPasswordWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthPassword:WindowSeconds") ?? 300;
// استرداد كلمة السر (طلب للحكيم + فحص الرابط + تأكيده): حد بالساعة
// ومتقسم بالعنوان + هاش الرقم في طلب الاسترداد، وبالعنوان بس في
// فحص الرابط وتأكيده (مفيش رقم في جسمهم).
var authPasswordResetLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthPasswordReset:PermitLimit") ?? 10;
var authPasswordResetWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:AuthPasswordReset:WindowSeconds") ?? 3600;
// إنشاء حالة: رفع ملفات وطابور مراجعة، فحدّه بالساعة ولكل مستخدم
// لوحده (فوق حد 3 حالات مفتوحة في الـhandler نفسه).
var caseCreateLimit = builder.Configuration.GetValue<int?>("RateLimiting:CaseCreate:PermitLimit") ?? 10;
var caseCreateWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:CaseCreate:WindowSeconds") ?? 3600;
// تفعيل بيان الإصدار (حكيم أو اعتماد CI): عملية نادرة، وحدّها
// الضيق بيمنع تخمين اعتماد النشر من غير ما يعطّل نشرًا حقيقيًا.
var manifestPublishLimit = builder.Configuration.GetValue<int?>("RateLimiting:ManifestPublish:PermitLimit") ?? 20;
var manifestPublishWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:ManifestPublish:WindowSeconds") ?? 3600;
// إرسال «شكوى أو اقتراح» العام: حد انفجار بالساعة لكل عميل فوق
// حدي الإزعاج في الـhandler نفسه (5/يوم للعنوان و5/30 يوم للرقم،
// من الجدول)، عشان المحاولات المرفوضة نفسها ما تبقاش إزعاج.
var feedbackLimit = builder.Configuration.GetValue<int?>("RateLimiting:Feedback:PermitLimit") ?? 10;
var feedbackWindowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:Feedback:WindowSeconds") ?? 3600;

builder.Services.AddRateLimiter(options =>
{
    // أي تجاوز بيرجع 429 (الافتراضي 503) ومعاه Retry-After بالثواني،
    // وجسم بنفس شكل Result الموحد ورسالة عربية، عشان الموبايل يعرضها
    // زي أي خطأ تاني بدل رد فاضي.
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var httpContext = context.HttpContext;

        // وقت الانتظار الحقيقي من العدّاد نفسه لو متاح، وإلا نافذة المسار
        var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : FallbackRetryAfterSecondsFor(httpContext);

        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        httpContext.Response.ContentType = "application/json; charset=utf-8";

        var result = Result.Failure(
            "محاولات كتير في وقت قصير. استنى شوية وحاول تاني.",
            "تم تجاوز حد المحاولات");
        var json = JsonSerializer.Serialize(result,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        await httpContext.Response.WriteAsync(json, cancellationToken);
    };

    int FallbackRetryAfterSeconds(PathString path) =>
        path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ? authLoginWindowSeconds
        : path.Equals("/api/auth/register", StringComparison.OrdinalIgnoreCase) ? authRegisterWindowSeconds
        : path.Equals("/api/auth/refresh", StringComparison.OrdinalIgnoreCase) ? authRefreshWindowSeconds
        : path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase) ? authLogoutWindowSeconds
        : path.Equals("/api/auth/change-password", StringComparison.OrdinalIgnoreCase) ? authPasswordWindowSeconds
        : path.StartsWithSegments("/api/auth/password-reset") ? 3600
        : path.Equals("/api/feedback", StringComparison.OrdinalIgnoreCase) ? feedbackWindowSeconds
        // تبرع الضيف نافذته ساعة: الاحتياطي لازم يبقى نافذة الساعة
        // مش النافذة العامة (دقيقة)، وإلا الانتظار المعروض يبقى غلط.
        : GuestDonationRateLimit.FallbackRetryAfterSeconds(
            path.Value, guestDonationWindowSeconds, rateLimitWindowSeconds);

    // إنشاء الحالة نافذته ساعة، ونفس المسار GET قراءة عامة بنافذة
    // الدقيقة، فالاحتياطي بيفرّق بالطريقة مش بالمسار بس.
    int FallbackRetryAfterSecondsFor(HttpContext httpContext) =>
        httpContext.Request.Method.Equals("POST", StringComparison.OrdinalIgnoreCase)
            && httpContext.Request.Path.Equals("/api/cases", StringComparison.OrdinalIgnoreCase)
            ? caseCreateWindowSeconds
            : httpContext.Request.Method.Equals("PUT", StringComparison.OrdinalIgnoreCase)
                && httpContext.Request.Path.StartsWithSegments("/api/admin/app-releases")
                ? manifestPublishWindowSeconds
                : FallbackRetryAfterSeconds(httpContext.Request.Path);

    // دخول: لكل عنوان + رقم هاتف لوحده، فمستخدمين ورا نفس عنوان الشبكة
    // ما يزحموش بعض، وتخمين كلمة سر رقم معين من عنوان واحد بيتوقف.
    options.AddPolicy("auth-login", context => RateLimitPolicy(context, "auth-login", () => RateLimitPartition.GetFixedWindowLimiter(
        AuthPhoneKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authLoginLimit,
            Window = TimeSpan.FromSeconds(authLoginWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // تسجيل مباشر (طلب موافقة عند الحكيم): نفس التقسيم، وحد بالساعة لأن
    // إنشاء الحساب مش حاجة بتتكرر كل دقيقة.
    options.AddPolicy("auth-register", context => RateLimitPolicy(context, "auth-register", () => RateLimitPartition.GetFixedWindowLimiter(
        AuthPhoneKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authRegisterLimit,
            Window = TimeSpan.FromSeconds(authRegisterWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // تجديد الجلسة: لكل عنوان + هاش رمز التجديد، ولو الرمز مش في الجسم
    // بنرجع للمستخدم المسجل لو التوكن موجود، وإلا للعنوان بس.
    options.AddPolicy("auth-refresh", context => RateLimitPolicy(context, "auth-refresh", () => RateLimitPartition.GetFixedWindowLimiter(
        AuthRefreshKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authRefreshLimit,
            Window = TimeSpan.FromSeconds(authRefreshWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // الخروج: نفس تقسيم التجديد (عنوان + هاش الرمز) عشان كل جلسة
    // ليها عدّادها، والخروج ما يزحمش جلسات تانية على نفس العنوان.
    options.AddPolicy("auth-logout", context => RateLimitPolicy(context, "auth-logout", () => RateLimitPartition.GetFixedWindowLimiter(
        AuthRefreshKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authLogoutLimit,
            Window = TimeSpan.FromSeconds(authLogoutWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // تغيير كلمة السر: محاولات كلمة سر حالية، فحدّه ضيق ولكل مستخدم
    // لوحده، فوق قفل المحاولات بتاع Identity نفسه.
    options.AddPolicy("auth-password", context => RateLimitPolicy(context, "auth-password", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPasswordLimit,
            Window = TimeSpan.FromSeconds(authPasswordWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // استرداد كلمة السر: المسارات التلاتة (طلب/فحص رابط/تأكيد)
    // مربوطة بالسياسة دي في AuthEndpoints، ولازم تتسجل هنا وإلا
    // كل طلب بيقع 500 قبل ما يوصل للـendpoint أصلًا.
    options.AddPolicy("auth-password-reset", context => RateLimitPolicy(context, "auth-password-reset", () => RateLimitPartition.GetFixedWindowLimiter(
        AuthPhoneKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPasswordResetLimit,
            Window = TimeSpan.FromSeconds(authPasswordResetWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // طلب حذف الحساب: محاولات كلمة سر، فحدّه ضيق ولكل حساب لوحده،
    // فوق قفل المحاولات بتاع Identity نفسه.
    options.AddPolicy("account-deletion", context => RateLimitPolicy(context, "account-deletion", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(5),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // قراءة عامة: قايمة الحالات وتفاصيل الحالة وصفحة المشاركة
    options.AddPolicy("public-read", context => RateLimitPolicy(context, "public-read", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = publicReadLimit,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // تبرع الضيف: ٥/ساعة لكل عنوان + جهاز مع بعض (هيدر X-Device-Id،
    // نفس قناة السقف اليومي)، فأجهزة مختلفة ورا نفس العنوان ما
    // بتشاركش عدّاد واحد. من غير هيدر الجهاز بيبقى unknown وطلبات
    // نفس العنوان من غير جهاز بتشارك عدّادها (شوف GuestDonationRateLimit).
    // مفيش طابور (الطلب الزيادة بياخد 429 على طول ومعاه Retry-After).
    options.AddPolicy("guest-donation", context => DonationRateLimitPolicy(context, "guest-donation", () => RateLimitPartition.GetFixedWindowLimiter(
        GuestDonationRateLimit.PartitionKey(
            context.Connection.RemoteIpAddress?.ToString(),
            context.Request.Headers["X-Device-Id"].FirstOrDefault()),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = guestDonationLimit,
            Window = TimeSpan.FromSeconds(guestDonationWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // «أثري» للزائر: صفحة بتتفتح وتتعمل refresh، فالحد أعلى من تبرع الضيف
    options.AddPolicy("guest-history", context => RateLimitPolicy(context, "guest-history", () => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = guestHistoryLimit,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // «تابع تبرعك»: بحث بكود قصير، فالحماية هي قلة المحاولات. المسجل ليه
    // مفتاحه لوحده، والزائر بعنوانه (نفس PublicClientKey).
    options.AddPolicy("donation-track", context => RateLimitPolicy(context, "donation-track", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = donationTrackLimit,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // رفع الإيصال بكود التبرع: الكود قصير زي «تابع تبرعك»، فالحماية هي قلة
    // المحاولات. النافذة ساعة والحد ٢٠ لكل عنوان، عشان كود غلط يتكرر كتير
    // مايبقاش قادر يجرّب، والملف ثقيل فمحدش بيرفع عشرين إيصال في ساعة بحاله.
    options.AddPolicy("donation-receipt-upload", context => DonationRateLimitPolicy(context, "donation-receipt-upload", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = donationReceiptLimit,
            Window = TimeSpan.FromSeconds(donationReceiptWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // صور الحالة: صفحة واحدة بتطلب عشر صور، فالحد أعلى
    // طابور الدفع ونبضاته: طلبات خفيفة ومتكررة أثناء التحويل،
    // فالحد أعلى من تبرع الضيف نفسه ومتقسم لكل عميل.
    options.AddPolicy("donation-queue", context => DonationRateLimitPolicy(context, "donation-queue", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 120,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // إنشاء حالة جديدة: لكل مستخدم مسجل لوحده، 10 محاولات في الساعة
    // افتراضياً (RateLimiting:CaseCreate)، و429 مع Retry-After.
    options.AddPolicy("case-create", context => RateLimitPolicy(context, "case-create", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = caseCreateLimit,
            Window = TimeSpan.FromSeconds(caseCreateWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    options.AddPolicy("public-media", context => RateLimitPolicy(context, "public-media", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = publicMediaLimit,
            Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    options.AddPolicy("manifest-publish", context => RateLimitPolicy(context, "manifest-publish", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = manifestPublishLimit,
            Window = TimeSpan.FromSeconds(manifestPublishWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));

    // «شكوى أو اقتراح»: لكل عميل لوحده (المسجل بمعرّفه والزائر
    // بعنوانه)، و429 مع Retry-After. الحدود الأطول (يوم/30 يوم)
    // في الـhandler من الجدول نفسه.
    options.AddPolicy("feedback", context => RateLimitPolicy(context, "feedback", () => RateLimitPartition.GetFixedWindowLimiter(
        PublicClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = feedbackLimit,
            Window = TimeSpan.FromSeconds(feedbackWindowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        })));
});

// مفتاح الحد: المستخدم المسجل لوحده، والزائر بعنوانه. ده بيشتغل بس لأن
// وسيط الـrate limiter بقى بعد المصادقة في ترتيب الـmiddleware تحت،
// فـcontext.User بيكون اتملّى من التوكن قبل ما المفتاح يتحسب.
static string PublicClientKey(HttpContext context) =>
    context.User.Identity?.IsAuthenticated == true
        ? $"user:{context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unknown"}"
        : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

// مفتاح الدخول/التسجيل: العنوان + هاش رقم الهاتف اللي الوسيط قرأه من
// الجسم. لو الرقم مش متاح بنرجع للعنوان بس.
static string AuthPhoneKey(HttpContext context) =>
    AuthRateLimitKey.ForPhoneHash(
        context.Connection.RemoteIpAddress?.ToString(),
        context.Items.TryGetValue(AuthRateLimitKeyMiddleware.PhoneHashItemKey, out var phoneHash)
            ? phoneHash as string
            : null);

// مفتاح التجديد: العنوان + هاش رمز التجديد، وإلا المستخدم المسجل،
// وإلا العنوان بس.
static string AuthRefreshKey(HttpContext context)
{
    var ip = context.Connection.RemoteIpAddress?.ToString();

    if (context.Items.TryGetValue(AuthRateLimitKeyMiddleware.RefreshTokenHashItemKey, out var tokenHash) &&
        tokenHash is string hash && !string.IsNullOrWhiteSpace(hash))
        return AuthRateLimitKey.ForRefreshTokenHash(ip, hash);

    return context.User.Identity?.IsAuthenticated == true
        ? AuthRateLimitKey.ForUser(ip, context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value)
        : AuthRateLimitKey.ForIp(ip);
}


// بوابة حدود المحاولات: مفتاح مؤقت عند الحكيم بيوقف قواعد حد
// المحاولات كلها (كل سياسات المعدل هنا + سقف تبرع الضيف اليومي
// في الـhandler) وقت التجربة ويرجّعها، واستثناءات أجهزة/حسابات
// التجربة المعتمدة بتعدّي حدود محاولات التبرع بس (تبرع الضيف
// بالساعة، طابور الدفع، رفع الإيصال) والمفتاح شغال. قواعد أمان
// الفلوس وقفل الحساب بعد محاولات كلمة سر غلط مش داخلة هنا أصلاً
// وبتفضل شغالة دايماً. القراءة من نسخة ذاكرة (IRateLimitGate)
// لأن تقسيم الحد متزامن ومينفعش يستنى قاعدة البيانات.
static IRateLimitGate RateLimitGate(HttpContext context) =>
    context.RequestServices.GetRequiredService<IRateLimitGate>();

static bool RateLimitsOff(HttpContext context) => !RateLimitGate(context).IsEnabled;

static bool DonationLimitsBypassed(HttpContext context)
{
    var gate = RateLimitGate(context);
    if (!gate.IsEnabled) return true;

    var deviceHash = GuestFingerprint.ComputeDevice(
        context.Request.Headers["X-Device-Id"].FirstOrDefault());
    Guid? userId = Guid.TryParse(
        context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var parsed)
        && parsed != Guid.Empty
        ? parsed
        : null;

    return gate.IsExemptDeviceHash(deviceHash) || gate.IsExemptUser(userId);
}

static RateLimitPartition<string> RateLimitPolicy(
    HttpContext context,
    string name,
    Func<RateLimitPartition<string>> limited) =>
    RateLimitsOff(context)
        ? RateLimitPartition.GetNoLimiter($"bypass:{name}")
        : limited();

// حدود محاولات التبرع: المفتاح المؤقت أو استثناء تجربة معتمد
static RateLimitPartition<string> DonationRateLimitPolicy(
    HttpContext context,
    string name,
    Func<RateLimitPartition<string>> limited) =>
    DonationLimitsBypassed(context)
        ? RateLimitPartition.GetNoLimiter($"bypass:{name}")
        : limited();

// Health Checks
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

// CORS: الأصول المضبوطة في Cors:AllowedOrigins (دومين الإنتاج في appsettings.json،
// وتتغيّر على السيرفر بـCors__AllowedOrigins__0 في wasel.env) مطابقة تامة، زائد
// localhost و127.0.0.1 و::1 بأي بورت دايمًا عشان تطوير الويب المحلي يكلم API
// الإنتاج من غير ما يتحجب. في Development فقط، لو القائمة فارغة، يُسمح بأي أصل.
// السياسة عامة بـUseCors تحت، فبتشمل الـAPI وSignalR negotiate والـhub.
// AllowAnyHeader بيغطي Authorization وX-Device-Id وأي header مخصص من الموبايل.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
var allowAnyOriginInDevelopment = allowedOrigins.Length == 0 && builder.Environment.IsDevelopment();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Default", policy =>
    {
        policy.AllowAnyMethod().AllowAnyHeader()
            .SetIsOriginAllowed(origin =>
                allowAnyOriginInDevelopment || CorsOriginPolicy.IsAllowed(origin, allowedOrigins))
            .AllowCredentials(); // SignalR يحتاج بيانات الاعتماد
    });
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase; 
        options.JsonSerializerOptions.WriteIndented = true; 
    });

// Coravel Scheduler
builder.Services.AddScheduler();
builder.Services.AddTransient<PledgeExpirationJob>();
builder.Services.AddTransient<DonationConfirmationExpiryJob>();
builder.Services.AddTransient<NotificationDispatchJob>();
builder.Services.AddTransient<LogCleanupJob>();
builder.Services.AddTransient<PendingFileCleanupJob>();
builder.Services.AddTransient<ReviewQueuePushJob>();
builder.Services.AddTransient<DonationQueueExpiryJob>();
builder.Services.AddTransient<AccountDeletionJob>();
builder.Services.AddTransient<RefreshTokenCleanupJob>();
builder.Services.AddScoped<Tawasol.Application.Interfaces.Services.ILogMaintenanceService, LogMaintenanceService>();

var app = builder.Build();

// 3. Middleware Configuration
// خلف وكيل عكسي أو حاوية: قراءة X-Forwarded-For/Proto حتى يُعرف العنوان والبروتوكول الأصلي
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// سطر واحد لكل طلب في اللوج، قبل أي حاجة تانية عشان يقيس الطلب كله
app.UseMiddleware<RequestLoggingMiddleware>();

// قبل معالج الاستثناءات: عشان يشوف كود الحالة النهائي ويمنع تسجيل الطلب مرتين
app.UseMiddleware<BusinessErrorLoggingMiddleware>();

app.UseMiddleware<ExceptionHandlingMiddleware>();

// Swagger: يعمل دائماً في Development، وفي أي بيئة أخرى فقط عند Swagger:Enabled=true.
// الواجهة على /swagger، والجذر / يحوّل إليها. لا علاقة له بالمصادقة: نقاط النهاية المحمية تبقى محمية.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Tawasol API v1");
        options.RoutePrefix = "swagger";
    });

    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

// الأدوار بيانات مرجعية: بنتأكد منها في كل بيئة عند البدء، مش بس لما الميجريشن
// بتشتغل تلقائي. لو الداتابيز لسه مش متظبطة بنسجل خطأ ونكمل، مش بنوقع التطبيق.
try
{
    await IdentityDataSeeder.EnsureRolesAsync(app.Services);
}
catch (Exception ex)
{
    Log.Error(ex, "تعذر التأكد من أدوار النظام عند بدء التطبيق. اتأكد إن الميجريشن اتنفذت على الداتابيز.");
}

// الترحيل والبذر عند البدء خلف إعداد صريح (مفعّل في appsettings.Development.json فقط)
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await DatabaseInitializer.InitializeDatabaseAsync(app.Services);
    await IdentityDataSeeder.SeedDataAsync(app.Services);
}

// نسخة ذاكرة بوابة حدود المحاولات (المفتاح المؤقت + استثناءات
// التجربة) بتتقرأ عند البدء، فأول طلب بعد إعادة التشغيل بيتحاسب
// بالحالة الحقيقية. فشل القراءة مش بيوقع التطبيق: البوابة بتفضل
// على الافتراضي الآمن (الحدود شغالة ومفيش استثناءات) وبتعيد
// المحاولة لوحدها.
await app.Services.GetRequiredService<IRateLimitGate>().RefreshAsync();
if (!app.Services.GetRequiredService<IRateLimitGate>().IsEnabled)
{
    Log.Warning("قواعد حد المحاولات موقوفة مؤقتاً من إعدادات الحكيم (rateLimiting.enabled = false)");
}


// HTTPS في الإنتاج بس: التطبيق نفسه بيشتغل HTTP جوه الحاوية وnginx بيفك الـTLS،
// بس لسه لازم نقول للمتصفح يفتكر إن الموقع HTTPS (HSTS)، ونحوّل أي طلب جاي HTTP.
// الـForwardedHeaders فوق بتخلي المخطط الصحيح يوصل من الوكيل، فالشرط إن الوكيل
// يبعت X-Forwarded-Proto (نفس اللي الكود بيعتمد عليه في عنوان العميل).
// في التطوير مابنفعّلهمش عشان ما نثبّتش localhost كـHTTPS في المتصفح.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// نقل الملفات القديمة من wwwroot/uploads إلى التخزين الخاص قبل تفعيل الملفات الثابتة (مرة واحدة)
var uploadsRoot = UploadStorage.GetRoot(app.Configuration, app.Environment.ContentRootPath);
var movedUploads = UploadStorage.MigrateLegacyFiles(
    app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), uploadsRoot);
if (movedUploads > 0)
{
    Log.Information("تم نقل {Count} ملف من wwwroot/uploads إلى {Path}", movedUploads, uploadsRoot);
}

app.UseStaticFiles();
app.UseCors("Default");

// المصادقة قبل حد المحاولات: تقسيم الحد حسب المستخدم المسجل ما بيشتغلش
// إلا لو التوكن اتقرأ الأول. وسيط مفاتيح الدخول بيقرأ رقم الهاتف/رمز
// التجديد من الجسم ويجهّز الهاش قبل ما العدّاد يتحسب.
app.UseAuthentication();

// إيقاف فوري لحساب طالب حذف: التوكن الحالي ما يعدّيش غير لمسار
// الحذف والخروج، قبل أي صلاحيات أو حد محاولات.
app.UseMiddleware<AccountDeletionGuardMiddleware>();

app.UseAuthorization();

app.UseMiddleware<AuthRateLimitKeyMiddleware>();
app.UseRateLimiter();

app.UseAntiforgery();

// بعد المصادقة: حتى يقرأ الوسطاء أدوار المستخدم من التوكن
app.UseMiddleware<MaintenanceModeMiddleware>();

// Setup Coravel Job
app.Services.UseScheduler(scheduler =>
{
    // كل ساعة: تذكير للمتبرع عند 24 ساعة، وتذكير أخير عند 44 ساعة، والإلغاء التلقائي بعد 48 ساعة
    scheduler.Schedule<PledgeExpirationJob>()
             .Hourly();

    // كل ساعة: تذكير أول عند ٤٨ ساعة، تذكير أخير في آخر ٦ ساعات، وتحرير عند ٧٢
    scheduler.Schedule<DonationConfirmationExpiryJob>()
             .Hourly();

    // كل دقيقة: عامل الـoutbox بياخد المستحق (المؤجل للهدوء
    // والمجمع وإعادة المحاولة) ويراجعه ويبعت ويسجل المحاولة.
    // منع التداخل عشان دقيقتين ما يبعتوش نفس الصف مرتين.
    scheduler.Schedule<NotificationDispatchJob>()
             .EveryMinute()
             .PreventOverlapping("notification-dispatch");

    // تنضيف جدول سجل الأخطاء مرة كل يوم (المساحة على السيرفر محدودة)
    scheduler.Schedule<LogCleanupJob>()
             .DailyAtHour(3);

    // إعادة محاولة حذف الملفات اللي فشلت بعد حذف صفوفها من الداتابيز
    scheduler.Schedule<PendingFileCleanupJob>()
             .EveryThirtyMinutes();

    // الـpush المجمّع لطوابير مراجعة الحكيم والباحث: المستحق بمرور الوقت
    // أو بعد انتهاء ساعات الهدوء، كل نص ساعة. المحفوظ والبادج فوريين
    // وقت الحدث نفسه، فالجوب ده للتنبيه المؤجل بس.
    scheduler.Schedule<ReviewQueuePushJob>()
             .EveryThirtyMinutes();

    // كل ١٥ ثانية: طوابير الدفع بتتحرك من الباك، الدور المنتهي بيتنقل
    // للي بعده ويتبث التحديث من غير اعتماد على heartbeat الموبايل.
    scheduler.Schedule<DonationQueueExpiryJob>()
             .EverySeconds(15)
             .PreventOverlapping("donation-queue-expiry");
    // حذف الحسابات المستحقة (30 يوم من الطلب) وصور البطاقات
    // المرفوضة اللي عدّى 30 يوم على رفضها: كل ساعة، ومرة عند بدء
    // التشغيل عشان أي ميعاد فات والسيرفر واقف يتنفذ أول ما يرجع.
    scheduler.Schedule<AccountDeletionJob>()
             .Hourly()
             .PreventOverlapping("account-deletion")
             .RunOnceAtStart();

    // تنضيف رموز التجديد اللي انتهى سقف عائلتها المطلق من أكثر من
    // 30 يوم: مرة كل يوم، على دفعات، من غير لمس أي صف سارٍ.
    scheduler.Schedule<RefreshTokenCleanupJob>()
             .DailyAtHour(4)
             .PreventOverlapping("refresh-token-cleanup");
});

// 4. Endpoint Mapping
app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapAccountEndpoints();
app.MapCaseEndpoints();
app.MapCaseReportEndpoints();
app.MapDonationEndpoints();
app.MapDonationQueueEndpoints();
app.MapUserEndpoints();
app.MapAdminEndpoints();
app.MapFileEndpoints();
app.MapSettingsEndpoints();
app.MapPublicAppSettingEndpoints();
app.MapFeedbackEndpoints();
app.MapAppReleaseEndpoints();
app.MapNotificationEndpoints();
app.MapAppDownloadEndpoints();
app.MapCaseShareEndpoints();
app.MapCaseShareImageEndpoints();
// الـhub مفتوح للاتصال المجهول عشان تتبع التبرع بالكود؛ الحماية جوه
// الـhub نفسه: المجموعات من التوكن، والانضمام لحالة/إحصائيات بيتطلب دخول.
app.MapHub<CaseHub>("/hubs/cases");
app.MapGet("/ping", () => "pong");

// إلزام الإيصال مقفول في الإنتاج = مخاطرة مقصودة ومؤقتة: بنطبع تحذير عشان
// تفضل ظاهرة في اللوج لحد ما الموبايل الجديد ينزل ويتفتح
if (app.Environment.IsProduction()
    && !app.Configuration.GetValue<bool>($"{DonationOptions.SectionName}:{nameof(DonationOptions.RequireReceiptForCaseDonation)}"))
{
    Log.Warning("إيصال التعهد مش إلزامي في الإنتاج: Donations:RequireReceiptForCaseDonation = false");
}

try
{
    Log.Information(">>> Tawasol API Starting...");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, ">>> Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// أعمدة جدول اللوج: مفيش Message ولا Exception ولا Properties، عشان مفيش نص حر ولا stack في الداتابيز
static ColumnOptions BuildErrorLogColumns()
{
    var columns = new ColumnOptions();
    columns.Store.Remove(StandardColumn.Message);
    columns.Store.Remove(StandardColumn.MessageTemplate);
    columns.Store.Remove(StandardColumn.Exception);
    columns.Store.Remove(StandardColumn.Properties);

    columns.AdditionalColumns =
    [
        new SqlColumn { ColumnName = "TraceId", DataType = SqlDbType.NVarChar, DataLength = 64, AllowNull = true },
        new SqlColumn { ColumnName = "Path", DataType = SqlDbType.NVarChar, DataLength = 400, AllowNull = true },
        new SqlColumn { ColumnName = "Method", DataType = SqlDbType.NVarChar, DataLength = 10, AllowNull = true },
        new SqlColumn { ColumnName = "StatusCode", DataType = SqlDbType.Int, AllowNull = true },
        new SqlColumn { ColumnName = "DurationMs", DataType = SqlDbType.Int, AllowNull = true },
        new SqlColumn { ColumnName = "UserId", DataType = SqlDbType.NVarChar, DataLength = 64, AllowNull = true },
        new SqlColumn { ColumnName = "UserRole", DataType = SqlDbType.NVarChar, DataLength = 32, AllowNull = true },
        new SqlColumn { ColumnName = "Category", DataType = SqlDbType.NVarChar, DataLength = 32, AllowNull = true }
    ];

    return columns;
}
