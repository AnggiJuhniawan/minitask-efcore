using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using BankingEfCore.Models;
using System;
using System.IO;
using System.Text.Json;

namespace BankingEfCore.Persistence
{
    /// <summary>
    /// BankingDbContext bertindak sebagai jembatan antara aplikasi C# dan database SQL Server.
    /// Ini mengelola koneksi database, melacak perubahan entitas (Change Tracking), dan memetakan objek ke tabel database (ORM).
    /// </summary>
    public class BankingDbContext : DbContext
    {
        // DbSet merepresentasikan tabel-tabel di database SQL Server.
        public DbSet<Customer> Customers { get; set; } = null!;
        public DbSet<Account> Accounts { get; set; } = null!;
        public DbSet<Transfer> Transfers { get; set; } = null!;
        public DbSet<LedgerEntry> LedgerEntries { get; set; } = null!;
        public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; } = null!;
        public DbSet<AuditEvent> AuditEvents { get; set; } = null!;
       // public DbSet<Branch> Branches { get; set; } = null!;

        // Constructor default untuk EF Core Tools (Migrations).
        public BankingDbContext()
        {
        }

        // Constructor untuk mempassing konfigurasi dari luar jika menggunakan Dependency Injection.
        public BankingDbContext(DbContextOptions<BankingDbContext> options) : base(options)
        {
        }

        /// <summary>
        /// Mengonfigurasi provider database dan koneksi jika tidak di-inject dari luar.
        /// Sangat berguna untuk aplikasi Konsol agar mudah dijalankan secara langsung.
        /// </summary>
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                string connectionString = null;

                try
                {
                    // Membaca connection string dari appsettings.json secara dinamis
                    string jsonPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
                    if (!File.Exists(jsonPath))
                    {
                        jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
                    }

                    if (File.Exists(jsonPath))
                    {
                        string jsonString = File.ReadAllText(jsonPath);
                        using var document = JsonDocument.Parse(jsonString);
                        if (document.RootElement.TryGetProperty("ConnectionStrings", out var connStrings) &&
                            connStrings.TryGetProperty("SqlServerConnection", out var sqlConn))
                        {
                            connectionString = sqlConn.GetString();
                        }
                    }
                }
                catch
                {
                    // Abaikan jika gagal membaca JSON
                }

                // Default fallback jika tidak ada appsettings.json atau belum dikonfigurasi
                if (string.IsNullOrEmpty(connectionString) || connectionString.Contains("TULIS_PASSWORD_DISINI"))
                {
                    connectionString = @"Server=localhost;Database=MiniBankingDb;User Id=sa;Password=PasswordBanking@123;TrustServerCertificate=True;";
                }

                optionsBuilder
                    .UseSqlServer(connectionString)
                    // Menampilkan log query SQL hasil generator EF Core ke Console
                    .LogTo(Console.WriteLine, LogLevel.Information)
                    // Menampilkan nilai parameter dalam log query SQL (berguna untuk debugging)
                    .EnableSensitiveDataLogging();
            }
        }

        /// <summary>
        /// Menggunakan Fluent API untuk mendefinisikan aturan skema tabel database (Constraints, Keys, Relasi, Precision).
        /// Fluent API lebih fleksibel dibanding Data Annotations untuk model perbankan yang kompleks.
        /// </summary>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ==========================================
            // 1. KONFIGURASI ENTITAS: CUSTOMER
            // ==========================================
            modelBuilder.Entity<Customer>(entity =>
            {
                entity.ToTable("Customers");
                entity.HasKey(c => c.Id);
                entity.Property(c => c.Name).IsRequired().HasMaxLength(100);
                entity.Property(c => c.Email).IsRequired().HasMaxLength(150);
                // Membuat index unik pada Email agar tidak ada email ganda.
                entity.HasIndex(c => c.Email).IsUnique();
            });

            // ==========================================
            // 2. KONFIGURASI ENTITAS: ACCOUNT
            // ==========================================
            modelBuilder.Entity<Account>(entity =>
            {
                entity.ToTable("Accounts");
                entity.HasKey(a => a.Id);
                
                // Menentukan presisi tipe data decimal untuk saldo (Balance) sebesar (18, 2).
                // Artinya: total 18 digit, dengan 2 digit di belakang koma. Sangat penting dalam sistem finansial!
                entity.Property(a => a.Balance)
                      .HasColumnType("decimal(18,2)")
                      .IsRequired();

                entity.Property(a => a.Status)
                      .IsRequired()
                      .HasMaxLength(20);

                // Membuat index unik pada AccountNumber (Nomor Rekening) agar tidak ada nomor rekening yang kembar.
                entity.HasIndex(a => a.AccountNumber).IsUnique();

                // Mengonfigurasi RowVersion sebagai Token Konkurensi Optimis (Optimistic Concurrency Token).
                // Di SQL Server, properti byte[] dengan IsRowVersion() akan dipetakan ke tipe data 'rowversion'.
                // SQL Server akan otomatis menaikkan nilai ini setiap kali baris data diubah.
                entity.Property(a => a.RowVersion)
                      .IsRowVersion()
                      .IsConcurrencyToken();

                // Relasi: Satu Customer memiliki Banyak Account (One-to-Many).
                entity.HasOne(a => a.Customer)
                      .WithMany(c => c.Accounts)
                      .HasForeignKey(a => a.CustomerId)
                      .OnDelete(DeleteBehavior.Cascade); // Jika customer didelete, akun ikut terdelete.
            });

            // ==========================================
            // 3. KONFIGURASI ENTITAS: TRANSFER
            // ==========================================
            modelBuilder.Entity<Transfer>(entity =>
            {
                entity.ToTable("Transfers");
                entity.HasKey(t => t.Id);

                // Nominal transfer menggunakan tipe decimal(18, 2).
                entity.Property(t => t.Amount)
                      .HasColumnType("decimal(18,2)")
                      .IsRequired();

                entity.Property(t => t.Status)
                      .IsRequired()
                      .HasMaxLength(20);

                // Index unik untuk IdempotencyKey agar satu transfer request dari client hanya bisa dieksekusi sekali.
                entity.HasIndex(t => t.IdempotencyKey).IsUnique();

                // Relasi Ganda ke Akun: Transfer memiliki rekening pengirim (Source) dan penerima (Destination).
                // Karena ada 2 relasi ke entitas yang sama, kita wajib mendefinisikannya secara eksplisit.
                
                // Relasi 1: Transfer -> SourceAccount (Akun Pengirim)
                entity.HasOne(t => t.SourceAccount)
                      .WithMany(a => a.SentTransfers)
                      .HasForeignKey(t => t.SourceAccountId)
                      // PENTING: Gunakan Restrict agar tidak terjadi error Multiple Cascade Paths di SQL Server.
                      .OnDelete(DeleteBehavior.Restrict);

                // Relasi 2: Transfer -> DestinationAccount (Akun Penerima)
                entity.HasOne(t => t.DestinationAccount)
                      .WithMany(a => a.ReceivedTransfers)
                      .HasForeignKey(t => t.DestinationAccountId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ==========================================
            // 4. KONFIGURASI ENTITAS: LEDGER ENTRY
            // ==========================================
            modelBuilder.Entity<LedgerEntry>(entity =>
            {
                entity.ToTable("LedgerEntries");
                entity.HasKey(l => l.Id);

                // Amount mutasi menggunakan tipe decimal(18, 2).
                entity.Property(l => l.Amount)
                      .HasColumnType("decimal(18,2)")
                      .IsRequired();

                entity.Property(l => l.Description)
                      .IsRequired()
                      .HasMaxLength(250);

                // Relasi: Satu Account memiliki banyak Ledger Entries (One-to-Many).
                entity.HasOne(l => l.Account)
                      .WithMany(a => a.LedgerEntries)
                      .HasForeignKey(l => l.AccountId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ==========================================
            // 5. KONFIGURASI ENTITAS: IDEMPOTENCY RECORD
            // ==========================================
            modelBuilder.Entity<IdempotencyRecord>(entity =>
            {
                entity.ToTable("IdempotencyRecords");
                // Menjadikan IdempotencyKey sebagai Primary Key.
                entity.HasKey(i => i.IdempotencyKey);
                entity.Property(i => i.IdempotencyKey).HasMaxLength(150);
                entity.Property(i => i.ResponseJson).IsRequired();
            });

            // ==========================================
            // 6. KONFIGURASI ENTITAS: AUDIT EVENT
            // ==========================================
            modelBuilder.Entity<AuditEvent>(entity =>
            {
                entity.ToTable("AuditEvents");
                entity.HasKey(ae => ae.Id);
                entity.Property(ae => ae.Actor).IsRequired().HasMaxLength(100);
                entity.Property(ae => ae.Action).IsRequired().HasMaxLength(150);
                entity.Property(ae => ae.Result).IsRequired().HasMaxLength(50);
            });

            // modelBuilder.Entity<Branch>(entity =>
            // {
            //     entity.ToTable("Branches");
            //     entity.HasKey(l => l.Id);
            // });

            // ==========================================
            // SEED DATA DUMMY (MENGISI DATA AWAL)
            // ==========================================
            // EF Core akan memasukkan data ini ke database saat perintah migrasi dijalankan (atau saat database di-update).
            
            // Definisikan Guid statis agar tidak berubah setiap kali migrasi dibuat/dijalankan.
            var customer1Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
            var customer2Id = Guid.Parse("22222222-2222-2222-2222-222222222222");

            var account1Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var account2Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

            modelBuilder.Entity<Customer>().HasData(
                new Customer { Id = customer1Id, Name = "Budi Santoso", Email = "budi@banklocal.com" },
                new Customer { Id = customer2Id, Name = "Siti Rahma", Email = "siti@banklocal.com" }
            );

            modelBuilder.Entity<Account>().HasData(
                new Account 
                { 
                    Id = account1Id, 
                    CustomerId = customer1Id, 
                    AccountNumber = "1000000001", 
                    Balance = 5000000.00m, // Saldo awal Rp 5.000.000
                    Status = "ACTIVE"
                },
                new Account 
                { 
                    Id = account2Id, 
                    CustomerId = customer2Id, 
                    AccountNumber = "1000000002", 
                    Balance = 1500000.00m, // Saldo awal Rp 1.500.000
                    Status = "ACTIVE"
                }
            );
        }
    }
}
