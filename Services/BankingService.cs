using Microsoft.EntityFrameworkCore;
using BankingEfCore.Models;
using BankingEfCore.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace BankingEfCore.Services
{
    public record AccountSummaryDto(string AccountNumber, string OwnerName, decimal Balance, string Status);

    /// <summary>
    /// BankingService berisi implementasi logika bisnis perbankan dan teknik optimasi query menggunakan EF Core.
    /// Menggunakan IDbContextFactory untuk kompatibilitas Blazor Interactive Server.
    /// </summary>
    public class BankingService
    {
        private readonly IDbContextFactory<BankingDbContext> _dbFactory;

        public BankingService(IDbContextFactory<BankingDbContext> dbFactory)
        {
            _dbFactory = dbFactory;
        }

        // =================================================================================
        // DEMO OPTIMASI 1: AsNoTracking (Query Read-Only Tanpa Overhead Tracking)
        // =================================================================================
        public async Task<List<Account>> GetAccountsReadOnlyAsync()
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            return await context.Accounts
                .AsNoTracking()
                .Include(a => a.Customer)
                .ToListAsync();
        }

        // =================================================================================
        // DEMO OPTIMASI 2: Projection (Menghindari Over-fetching Kolom)
        // =================================================================================
        public async Task<List<AccountSummaryDto>> GetAccountSummariesAsync()
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            return await context.Accounts
                .AsNoTracking()
                .Select(a => new AccountSummaryDto(
                    a.AccountNumber,
                    a.Customer.Name,
                    a.Balance,
                    a.Status
                ))
                .ToListAsync();
        }

        // =================================================================================
        // DEMO OPTIMASI 3: Pagination (Pagination data untuk menghindari muatan berlebih)
        // =================================================================================
        public async Task<List<LedgerEntry>> GetLedgerEntriesPagedAsync(string accountNumber, int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 10;
            int skipCount = (page - 1) * pageSize;

            using var context = await _dbFactory.CreateDbContextAsync();
            return await context.LedgerEntries
                .AsNoTracking()
                .Where(le => le.Account.AccountNumber == accountNumber)
                .OrderByDescending(le => le.CreatedAt)
                .Skip(skipCount)
                .Take(pageSize)
                .ToListAsync();
        }

        // =================================================================================
        // TRANSAKSI TRANSFER DANA ATOMIK
        // =================================================================================
        public async Task<bool> ExecuteTransferAsync(
            string sourceAccNum, 
            string destAccNum, 
            decimal amount, 
            string idempotencyKey, 
            string actor, 
            Guid correlationId)
        {
            if (amount <= 0)
            {
                throw new ArgumentException("Jumlah transfer harus lebih besar dari 0.");
            }

            if (sourceAccNum == destAccNum)
            {
                throw new ArgumentException("Rekening asal dan tujuan tidak boleh sama.");
            }

            using var context = await _dbFactory.CreateDbContextAsync();

            // Cek Idempotensi
            var existingRequest = await context.IdempotencyRecords
                .SingleOrDefaultAsync(ir => ir.IdempotencyKey == idempotencyKey);
            
            if (existingRequest != null)
            {
                return true;
            }

            using var transaction = await context.Database.BeginTransactionAsync();
            
            try
            {
                var sourceAccount = await context.Accounts
                    .SingleOrDefaultAsync(a => a.AccountNumber == sourceAccNum);

                var destAccount = await context.Accounts
                    .SingleOrDefaultAsync(a => a.AccountNumber == destAccNum);

                if (sourceAccount == null || destAccount == null)
                {
                    throw new InvalidOperationException("Salah satu atau kedua nomor rekening tidak ditemukan.");
                }

                if (sourceAccount.Status != "ACTIVE")
                {
                    throw new InvalidOperationException("Rekening asal diblokir atau sudah ditutup.");
                }
                if (destAccount.Status != "ACTIVE")
                {
                    throw new InvalidOperationException("Rekening tujuan tidak aktif.");
                }

                if (sourceAccount.Balance < amount)
                {
                    throw new InvalidOperationException("Saldo rekening asal tidak mencukupi.");
                }

                sourceAccount.Balance -= amount;
                destAccount.Balance += amount;

                var transfer = new Transfer
                {
                    Id = Guid.NewGuid(),
                    SourceAccountId = sourceAccount.Id,
                    DestinationAccountId = destAccount.Id,
                    Amount = amount,
                    TransactionDate = DateTime.UtcNow,
                    Status = "SUCCESS",
                    IdempotencyKey = idempotencyKey
                };
                context.Transfers.Add(transfer);

                var debitLedger = new LedgerEntry
                {
                    Id = Guid.NewGuid(),
                    AccountId = sourceAccount.Id,
                    Amount = -amount,
                    Description = $"Transfer ke Rek. {destAccNum}",
                    CreatedAt = DateTime.UtcNow
                };
                
                var creditLedger = new LedgerEntry
                {
                    Id = Guid.NewGuid(),
                    AccountId = destAccount.Id,
                    Amount = amount,
                    Description = $"Terima transfer dari Rek. {sourceAccNum}",
                    CreatedAt = DateTime.UtcNow
                };
                
                context.LedgerEntries.Add(debitLedger);
                context.LedgerEntries.Add(creditLedger);

                var idempotency = new IdempotencyRecord
                {
                    IdempotencyKey = idempotencyKey,
                    ResponseJson = JsonSerializer.Serialize(new { Success = true, Message = "Transfer berhasil." }),
                    CreatedAt = DateTime.UtcNow
                };
                context.IdempotencyRecords.Add(idempotency);

                var audit = new AuditEvent
                {
                    Id = Guid.NewGuid(),
                    Actor = actor,
                    Action = "TRANSFER",
                    Timestamp = DateTime.UtcNow,
                    Result = "SUCCESS",
                    CorrelationId = correlationId
                };
                context.AuditEvents.Add(audit);

                await context.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await transaction.RollbackAsync();
                await LogAuditFailureAsync(actor, "TRANSFER_CONCURRENCY_FAIL", correlationId);
                throw;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                await LogAuditFailureAsync(actor, $"TRANSFER_FAILED: {ex.Message}", correlationId);
                return false;
            }
        }

        private async Task LogAuditFailureAsync(string actor, string failureMessage, Guid correlationId)
        {
            try
            {
                using var auditContext = await _dbFactory.CreateDbContextAsync();
                var audit = new AuditEvent
                {
                    Id = Guid.NewGuid(),
                    Actor = actor,
                    Action = "TRANSFER_FAILURE",
                    Timestamp = DateTime.UtcNow,
                    Result = failureMessage,
                    CorrelationId = correlationId
                };
                auditContext.AuditEvents.Add(audit);
                await auditContext.SaveChangesAsync();
            }
            catch
            {
                // Ignored
            }
        }

        // =================================================================================
        // OPERASI CRUD: CUSTOMER (NASABAH)
        // =================================================================================
        public async Task<Customer> CreateCustomerAsync(string name, string email)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var customer = new Customer
            {
                Id = Guid.NewGuid(),
                Name = name,
                Email = email
            };
            context.Customers.Add(customer);
            await context.SaveChangesAsync();
            return customer;
        }

        public async Task<List<Customer>> GetAllCustomersAsync()
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            return await context.Customers
                .AsNoTracking()
                .Include(c => c.Accounts)
                .ToListAsync();
        }

        public async Task<bool> UpdateCustomerAsync(Guid customerId, string newName, string newEmail)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var customer = await context.Customers.FindAsync(customerId);
            if (customer == null) return false;

            customer.Name = newName;
            customer.Email = newEmail;
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteCustomerAsync(Guid customerId)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var customer = await context.Customers
                .Include(c => c.Accounts)
                .FirstOrDefaultAsync(c => c.Id == customerId);

            if (customer == null) return false;

            context.Customers.Remove(customer);
            await context.SaveChangesAsync();
            return true;
        }

        // =================================================================================
        // OPERASI CRUD: ACCOUNT (REKENING)
        // =================================================================================
        public async Task<Account> CreateAccountAsync(Guid customerId, string accountNumber, decimal initialBalance)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var customer = await context.Customers.FindAsync(customerId);
            if (customer == null)
            {
                throw new InvalidOperationException("Nasabah tidak ditemukan.");
            }

            var existingAcc = await context.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (existingAcc != null)
            {
                throw new InvalidOperationException($"Nomor rekening '{accountNumber}' sudah terdaftar.");
            }

            var account = new Account
            {
                Id = Guid.NewGuid(),
                CustomerId = customerId,
                AccountNumber = accountNumber,
                Balance = initialBalance,
                Status = "ACTIVE"
            };

            context.Accounts.Add(account);
            await context.SaveChangesAsync();
            return account;
        }

        public async Task<List<Account>> GetAllAccountsWithCustomerAsync()
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            return await context.Accounts
                .AsNoTracking()
                .Include(a => a.Customer)
                .ToListAsync();
        }

        public async Task<bool> UpdateAccountStatusAsync(string accountNumber, string newStatus)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var account = await context.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (account == null) return false;

            account.Status = newStatus;
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DepositBalanceAsync(string accountNumber, decimal amount)
        {
            if (amount <= 0) throw new ArgumentException("Jumlah deposit harus lebih besar dari 0.");

            using var context = await _dbFactory.CreateDbContextAsync();
            var account = await context.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (account == null) return false;

            account.Balance += amount;
            
            var ledger = new LedgerEntry
            {
                Id = Guid.NewGuid(),
                AccountId = account.Id,
                Amount = amount,
                Description = "Top-Up / Setor Saldo Manual",
                CreatedAt = DateTime.UtcNow
            };
            context.LedgerEntries.Add(ledger);

            await context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAccountAsync(string accountNumber)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            var account = await context.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (account == null) return false;

            context.Accounts.Remove(account);
            await context.SaveChangesAsync();
            return true;
        }
    }
}
