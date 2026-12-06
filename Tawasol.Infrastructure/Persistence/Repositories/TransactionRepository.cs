using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class TransactionRepository(AppDbContext context) : BaseRepository<Transaction>(context), ITransactionRepository
{
}
