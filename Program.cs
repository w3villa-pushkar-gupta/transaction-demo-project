using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

public class Account
{
    public int Id { get; set; }
    public decimal Balance { get; set; }
}

public class BankingContext : DbContext
{
    public DbSet<Account> Accounts { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder
            .UseSqlite("Data Source=banking.db")
            .LogTo(Console.WriteLine, LogLevel.Information);
    }
}

class Program
{
    static async Task Main()
    {
        using var context = new BankingContext();
        await context.Database.EnsureDeletedAsync(); 
        await context.Database.EnsureCreatedAsync();

        // Seed 2 accounts
        context.Accounts.AddRange(
            new Account { Balance = 1000 },
            new Account { Balance = 500 }
        );
        await context.SaveChangesAsync();

        var service = new MoneyTransferService(context,
            LoggerFactory.Create(b => b.AddConsole()).CreateLogger<MoneyTransferService>());

        await service.TransferAsync(1, 2, 200);

        // Show balances after rollback
        var acc1 = await context.Accounts.FindAsync(1);
        var acc2 = await context.Accounts.FindAsync(2);
        Console.WriteLine($"Final Balances: Acc1={acc1.Balance}, Acc2={acc2.Balance}");
    }
}

public class MoneyTransferService
{
    private readonly BankingContext _context;
    private readonly ILogger<MoneyTransferService> _logger;

    public MoneyTransferService(BankingContext context, ILogger<MoneyTransferService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task TransferAsync(int fromAccountId, int toAccountId, decimal amount)
    {
        using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            _logger.LogInformation("Starting transfer of {Amount} from {From} to {To}",
                amount, fromAccountId, toAccountId);

            var fromAccount = await _context.Accounts.FindAsync(fromAccountId);
            var toAccount = await _context.Accounts.FindAsync(toAccountId);

            if (fromAccount.Balance < amount)
                throw new Exception("Insufficient funds.");

            _logger.LogInformation("Debiting {Amount} from Account {From}", amount, fromAccountId);
            fromAccount.Balance -= amount;
            await _context.SaveChangesAsync();

            // Intentionally fail
            throw new Exception("Simulated failure after debit!");

            _logger.LogInformation("Crediting {Amount} to Account {To}", amount, toAccountId);
            toAccount.Balance += amount;
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
            _logger.LogInformation("Transaction committed successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during transfer. Rolling back.");
            await transaction.RollbackAsync();
            _logger.LogInformation("Rollback complete. No partial changes applied.");
        }
    }
}
