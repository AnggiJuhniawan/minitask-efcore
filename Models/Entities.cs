using System;
using System.Collections.Generic;

namespace BankingEfCore.Models
{
    /// <summary>
    /// Entitas Customer merepresentasikan nasabah bank.
    /// </summary>
    public class Customer
    {
        // Primary Key unik untuk setiap nasabah.
        public Guid Id { get; set; }

        // Nama lengkap nasabah.
        public string Name { get; set; } = string.Empty;

        // Alamat email unik nasabah.
        public string Email { get; set; } = string.Empty;

        // Relasi navigasi ke akun-akun yang dimiliki oleh nasabah (One-to-Many).
        public ICollection<Account> Accounts { get; set; } = new List<Account>();
    }

    /// <summary>
    /// Entitas Account merepresentasikan rekening bank nasabah.
    /// </summary>
    public class Account
    {
        // Primary Key unik rekening.
        public Guid Id { get; set; }

        // Foreign Key ke tabel Customer.
        public Guid CustomerId { get; set; }

        // Nomor rekening unik (contoh: 1000000001).
        public string AccountNumber { get; set; } = string.Empty;

        // Saldo rekening. Dalam perbankan, wajib menggunakan decimal dengan presisi yang tepat.
        public decimal Balance { get; set; }

        // Status rekening: "ACTIVE", "BLOCKED", atau "CLOSED".
        public string Status { get; set; } = "ACTIVE";

        // Token Konkurensi (Concurrency Token) untuk mencegah Lost Updates (Optimistic Concurrency).
        // EF Core akan mendeteksi apakah baris data diubah oleh proses lain secara bersamaan.
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        // Relasi navigasi ke entitas Customer (Many-to-One).
        public Customer Customer { get; set; } = null!;

        // Relasi navigasi ke catatan ledger (mutasi masuk/keluar) pada rekening ini.
        public ICollection<LedgerEntry> LedgerEntries { get; set; } = new List<LedgerEntry>();

        // Relasi navigasi untuk transfer yang dikirim dari rekening ini (sebagai Source).
        public ICollection<Transfer> SentTransfers { get; set; } = new List<Transfer>();

        // Relasi navigasi untuk transfer yang diterima ke rekening ini (sebagai Destination).
        public ICollection<Transfer> ReceivedTransfers { get; set; } = new List<Transfer>();
    }

    /// <summary>
    /// Entitas Transfer merepresentasikan log transaksi transfer uang antar-rekening.
    /// </summary>
    public class Transfer
    {
        // Primary Key transaksi transfer.
        public Guid Id { get; set; }

        // Foreign Key ke rekening pengirim (Source Account).
        public Guid SourceAccountId { get; set; }

        // Foreign Key ke rekening penerima (Destination Account).
        public Guid DestinationAccountId { get; set; }

        // Nominal uang yang ditransfer. Wajib bertipe decimal.
        public decimal Amount { get; set; }

        // Tanggal dan waktu transaksi transfer dilakukan.
        public DateTime TransactionDate { get; set; }

        // Status transaksi: "SUCCESS" atau "FAILED".
        public string Status { get; set; } = "SUCCESS";

        // Kunci Idempotensi unik dari klien untuk mencegah transfer berulang dengan request yang sama.
        public string IdempotencyKey { get; set; } = string.Empty;

        // Relasi navigasi ke rekening pengirim.
        public Account SourceAccount { get; set; } = null!;

        // Relasi navigasi ke rekening penerima.
        public Account DestinationAccount { get; set; } = null!;
    }

    /// <summary>
    /// Entitas LedgerEntry mencatat mutasi rekening (double-entry bookkeeping minimal).
    /// Setiap transaksi transfer sukses menghasilkan minimal 2 ledger entry: debit di akun pengirim dan credit di akun penerima.
    /// </summary>
    public class LedgerEntry
    {
        // Primary Key mutasi ledger.
        public Guid Id { get; set; }

        // Foreign Key ke rekening yang mengalami mutasi saldo.
        public Guid AccountId { get; set; }

        // Nilai mutasi saldo. Negatif (-) untuk debit (uang keluar), Positif (+) untuk credit (uang masuk).
        public decimal Amount { get; set; }

        // Keterangan transaksi (misal: "Transfer ke rekening 100002" atau "Terima transfer dari 100001").
        public string Description { get; set; } = string.Empty;

        // Waktu pencatatan mutasi saldo.
        public DateTime CreatedAt { get; set; }

        // Relasi navigasi ke rekening pemilik ledger ini.
        public Account Account { get; set; } = null!;
    }

    /// <summary>
    /// Entitas IdempotencyRecord menyimpan data request untuk mencegah eksekusi ulang pada request yang sama.
    /// </summary>
    public class IdempotencyRecord
    {
        // Kunci idempotensi unik dari klien sebagai Primary Key.
        public string IdempotencyKey { get; set; } = string.Empty;

        // JSON response yang dikembalikan dari request sebelumnya agar bisa direplay tanpa proses ulang database.
        public string ResponseJson { get; set; } = string.Empty;

        // Waktu pembuatan catatan idempotensi.
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>
    /// Entitas AuditEvent mencatat jejak audit (Audit Trail) untuk keperluan kepatuhan (Compliance) perbankan.
    /// </summary>
    public class AuditEvent
    {
        // Primary Key audit log.
        public Guid Id { get; set; }

        // Nama pengguna/sistem yang melakukan aksi (misal: "OPERATOR_DEVI", "CUSTOMER_ALEX").
        public string Actor { get; set; } = string.Empty;

        // Aksi yang dilakukan (misal: "CREATE_ACCOUNT", "INITIATE_TRANSFER").
        public string Action { get; set; } = string.Empty;

        // Waktu aksi terjadi.
        public DateTime Timestamp { get; set; }

        // Hasil dari aksi tersebut ("SUCCESS", "FAILED").
        public string Result { get; set; } = string.Empty;

        // ID Korelasi (Correlation ID) untuk melacak seluruh rangkaian log dalam satu alur request.
        public Guid CorrelationId { get; set; }
    }

    public class Branch
    {
        public Guid Id { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
    }

}
