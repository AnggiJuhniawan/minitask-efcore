# 📘 Panduan EF Core: Migrations (C# ➔ SQL), Scaffolding (SQL ➔ C#), & Modifikasi Skema Tabel

Dokumen ini berisi panduan lengkap dua arah tentang **cara memperbarui, menambah, mengubah, dan menghapus kolom/tabel di EF Core**, baik dari sudut pandang **Code-First (C# ke Database)** maupun **Database-First (Database ke C#)**.

---

## 🔄 1. Perubahan Skema dari C# ke SQL Server (Code-First Workflow)

Pendekatan ini digunakan saat Anda mengubah kelas C# (`Entities.cs` / `BankingDbContext.cs`) dan ingin menerapkan perubahannya ke database SQL Server **tanpa menghapus data yang ada**.

```mermaid
flowchart LR
    A["1. Ubah Kode C#\n(Tambah/Hapus/Ubah Properti)"] --> B["2. CLI: dotnet ef migrations add\n(Deteksi Perubahan C#)"]
    B --> C["3. CLI: dotnet ef database update\n(ALTER / DROP TABLE di SQL)"]
```

### A. Menambah Kolom / Properti Baru
1. Tambahkan properti baru di entitas `Customer` pada `Entities.cs`:
   ```csharp
   public string? PhoneNumber { get; set; }
   ```
2. Jalankan perintah di Terminal:
   ```bash
   dotnet ef migrations add TambahPhoneNumber
   dotnet ef database update
   ```
   *SQL Server mengeksekusi:* `ALTER TABLE Customers ADD PhoneNumber NVARCHAR(MAX) NULL;`

### B. Mengubah Nama atau Tipe Data Kolom
1. Ubah konfigurasi tipe data di `BankingDbContext.cs`:
   ```csharp
   entity.Property(c => c.Name).HasMaxLength(200); // Mengubah panjang dari 100 ke 200
   ```
2. Jalankan perintah di Terminal:
   ```bash
   dotnet ef migrations add UbahPanjangNamaCustomer
   dotnet ef database update
   ```
   *SQL Server mengeksekusi:* `ALTER TABLE Customers ALTER COLUMN Name NVARCHAR(200) NOT NULL;`

### C. Menghapus Kolom (DROP COLUMN)
1. Hapus properti dari file `Entities.cs` (misal menghapus properti `Email`).
2. Jalankan perintah di Terminal:
   ```bash
   dotnet ef migrations add HapusEmailCustomer
   dotnet ef database update
   ```
   *SQL Server mengeksekusi:* `ALTER TABLE Customers DROP COLUMN Email;`

### D. Menghapus Seluruh Tabel (DROP TABLE)
1. Hapus (atau beri komentar) baris `DbSet<Branch>` di `BankingDbContext.cs`:
   ```csharp
   // public DbSet<Branch> Branches { get; set; }
   ```
2. Hapus kelas entitas `Branch` di `Entities.cs`.
3. Jalankan perintah di Terminal:
   ```bash
   dotnet ef migrations add HapusTabelBranch
   dotnet ef database update
   ```
   *SQL Server mengeksekusi:* `DROP TABLE [Branches];` *(Tabel lain dan data lain tetap aman!)*

### E. Pengaturan Primary Key (PK) & Foreign Key (FK)
- **Primary Key (`HasKey`)**:
  ```csharp
  modelBuilder.Entity<Customer>().HasKey(c => c.Id);
  ```
- **Foreign Key (`HasForeignKey`)**:
  ```csharp
  modelBuilder.Entity<Account>()
      .HasOne(a => a.Customer)
      .WithMany(c => c.Accounts)
      .HasForeignKey(a => a.CustomerId)
      .OnDelete(DeleteBehavior.Cascade);
  ```

### F. Membatalkan (Rollback) Migrasi Terakhir
Jika Anda ingin membatalkan perubahan migrasi yang baru saja diterapkan:
```bash
# 1. Kembalikan versi database ke nama migrasi sebelumnya
dotnet ef database update NamaMigrasiSebelumnya

# 2. Hapus file migrasi C# terakhir
dotnet ef migrations remove
```

---

## 🔀 2. Perubahan dari SQL Server ke C# (Database-First Scaffolding)

Pendekatan ini terjadi saat tabel/kolom diubah atau dibuat **langsung di SQL Server Management Studio (SSMS)**, dan Anda ingin memperbarui kode C# agar otomatis menyesuaikan struktur SQL Server.

```mermaid
flowchart LR
    A["1. Ubah Tabel di SSMS\n(ALTER / CREATE / DROP TABLE)"] --> B["2. CLI: dotnet ef dbcontext scaffold\n(Baca Struktur SQL)"]
    B --> C["3. Kode C# Ter-update Otomatis\n(Entities.cs & DbContext)"]
```

### Skenario: Anda menambah atau menghapus tabel langsung di SQL Server SSMS.
1. Buka Terminal di direktori proyek.
2. Jalankan perintah **Scaffold**:
   ```bash
   dotnet ef dbcontext scaffold "Server=localhost;Database=MiniBankingDb;User Id=sa;Password=PasswordBanking@123;TrustServerCertificate=True;" Microsoft.EntityFrameworkCore.SqlServer -o Models --force
   ```
3. **Hasilnya**: EF Core akan membaca struktur tabel terbaru di SQL Server dan **otomatis meregenerasi file C#** (`Entities.cs` dan `BankingDbContext.cs`) sesuai kondisi SQL Server saat itu.

---

## 🧹 3. Reset Database (EnsureDeleted & EnsureCreated)

Metode ini digunakan untuk **lingkungan belajar/latihan lokal** saat data lama tidak masalah jika terhapus.

```csharp
// Di Program.cs
using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BankingDbContext>>();
    using var db = await dbFactory.CreateDbContextAsync();
    
    // 1. Hapus seluruh database & tabel lama
    await db.Database.EnsureDeletedAsync();
    
    // 2. Buat ulang database & tabel baru dari kode C# paling akhir
    await db.Database.EnsureCreatedAsync();
}
```

---

## 📊 4. Perbandingan Lengkap Metode Update

| Fitur | Code-First Migrations (`dotnet ef migrations`) | Database-First Scaffolding (`dotnet ef scaffold`) | Reset DB (`EnsureDeleted` & `EnsureCreated`) |
| :--- | :--- | :--- | :--- |
| **Arah Perubahan** | C# $\rightarrow$ SQL Server | SQL Server $\rightarrow$ C# | C# $\rightarrow$ SQL Server |
| **Hapus Tabel** | Menghapus tabel spesifik via `DROP TABLE` | Mengikuti kondisi SQL Server | Menghapus seluruh DB lalu buat baru |
| **Status Data Lain** | **Aman & Tidak Terhapus** 🟢 | **Aman & Tidak Terhapus** 🟢 | **Terhapus Total (Reset)** 🔴 |
| **Kapan Digunakan** | Pengembangan standar industri & Production. | Database warisan (*Legacy DB*) / Diubah oleh DB Administrator. | Latihan lokal & Reset data dummy unit test. |
| **Perintah Utama** | `dotnet ef migrations add`<br>`dotnet ef database update` | `dotnet ef dbcontext scaffold` | `EnsureDeletedAsync()`<br>`EnsureCreatedAsync()` |
