/* =====================================================================
   B59 - إصلاح بيانات: PledgedAmount في البنود
   =====================================================================
   ليه؟
   قبل B59، التعهد العيني كان بيزوّد PledgedAmount في البند لحظة التعهد
   (CaseItem.Pledge جوه PledgeInKindDonationCommandHandler). بعد B59
   الكمية بتتحجز بعد قبول الحكيم بس، يعني التعهدات اللي لسه Pending
   مابقتش محسوبة في PledgedAmount.

   المشكلة: التعهدات الـ Pending اللي موجودة دلوقتي في الداتابيز اتزادت
   فعلاً في PledgedAmount قبل التغيير. لازم تتشال، وإلا الرقم هيفضل
   أعلى من الحقيقة، ولما الحكيم يقبل التعهد الكمية هتتزود تاني.

   القاعدة اللي الكود بيحافظ عليها بعد B59:
   PledgedAmount = مجموع كميات التعهدات اللي حالتها Verified أو Delivered
   (وبحد أدنى FulfilledAmount عشان البيانات القديمة)

   طريقة التنفيذ: شغّل القسم ١ الأول واقرا الأرقام، وبعدها القسم ٢.
   لو في صف Difference أكبر من PledgedStillPending، يبقى فيه سبب تاني
   للفرق مش التغيير ده: وقف ومتبعتش، وابعتلي الصف.
   ===================================================================== */

/* ---------------------------------------------------------------------
   ١) تقرير قبل التنفيذ (قراءة بس)
   Status في InKindDonations: 0 Pending / 1 Verified / 2 Delivered /
   3 Rejected / 4 Cancelled
   --------------------------------------------------------------------- */
SELECT
    ci.[Id]                                                            AS [ItemId],
    ci.[Name]                                                          AS [ItemName],
    ci.[TargetAmount],
    ci.[FulfilledAmount],
    ci.[PledgedAmount]                                                 AS [PledgedAmountNow],
    SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END)   AS [PledgedFromAccepted],
    SUM(CASE WHEN d.[Status] = 0 THEN d.[Quantity] ELSE 0 END)         AS [PledgedStillPending],
    ci.[PledgedAmount]
        - SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END) AS [Difference]
FROM [CaseItems] ci
INNER JOIN [InKindDonations] d ON d.[CaseItemId] = ci.[Id]
GROUP BY ci.[Id], ci.[Name], ci.[TargetAmount], ci.[FulfilledAmount], ci.[PledgedAmount]
ORDER BY [Difference] DESC;

/* ---------------------------------------------------------------------
   ٢) الإصلاح (بيتغيّر PledgedAmount بس، وStatus مابنلمسهوش)
   --------------------------------------------------------------------- */
BEGIN TRANSACTION;

UPDATE ci
SET ci.[PledgedAmount] = CASE
        WHEN x.[Accepted] > ci.[FulfilledAmount] THEN x.[Accepted]
        ELSE ci.[FulfilledAmount]
    END
FROM [CaseItems] ci
CROSS APPLY (
    SELECT SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END) AS [Accepted]
    FROM [InKindDonations] d
    WHERE d.[CaseItemId] = ci.[Id]
) x
WHERE EXISTS (SELECT 1 FROM [InKindDonations] d2 WHERE d2.[CaseItemId] = ci.[Id])
  AND ci.[PledgedAmount] <> CASE
        WHEN x.[Accepted] > ci.[FulfilledAmount] THEN x.[Accepted]
        ELSE ci.[FulfilledAmount]
    END;

SELECT @@ROWCOUNT AS [RowsFixed];

COMMIT TRANSACTION;

/* ---------------------------------------------------------------------
   ٣) تحقق بعد التنفيذ: المفروض Difference تبقى صفر لكل الصفوف
   --------------------------------------------------------------------- */
SELECT
    ci.[Id]                                                            AS [ItemId],
    ci.[Name]                                                          AS [ItemName],
    ci.[PledgedAmount],
    ci.[FulfilledAmount],
    SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END)   AS [PledgedFromAccepted],
    ci.[PledgedAmount]
        - SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END) AS [Difference]
FROM [CaseItems] ci
INNER JOIN [InKindDonations] d ON d.[CaseItemId] = ci.[Id]
GROUP BY ci.[Id], ci.[Name], ci.[PledgedAmount], ci.[FulfilledAmount]
HAVING ci.[PledgedAmount]
        - SUM(CASE WHEN d.[Status] IN (1, 2) THEN d.[Quantity] ELSE 0 END) <> 0;

/* ---------------------------------------------------------------------
   ٤) بنود حالتها مش مطابقة لأرقامها. دي للمراجعة بس، السكربت مابيغيّرهاش
   لأن Status بيدخل في منطق إغلاق الحالة.
   CaseItems.Status: 0 Available / 1 Pledged / 2 Delivered
   --------------------------------------------------------------------- */
SELECT
    ci.[Id]          AS [ItemId],
    ci.[Name]        AS [ItemName],
    ci.[CaseId],
    ci.[Status]      AS [StatusNow],
    ci.[TargetAmount],
    ci.[PledgedAmount],
    ci.[FulfilledAmount],
    CASE
        WHEN ci.[FulfilledAmount] >= ci.[TargetAmount] THEN 2
        WHEN ci.[PledgedAmount] >= ci.[TargetAmount] THEN 1
        ELSE 0
    END              AS [ExpectedStatus]
FROM [CaseItems] ci
WHERE ci.[Status] <> CASE
        WHEN ci.[FulfilledAmount] >= ci.[TargetAmount] THEN 2
        WHEN ci.[PledgedAmount] >= ci.[TargetAmount] THEN 1
        ELSE 0
    END;
