# Panduan Lengkap: Entity Framework Core & SQL Server (Bootcamp Banking)

Dokumen ini berisi penjelasan lengkap, alur aplikasi, langkah pembuatan di **Visual Studio**, serta penjelasan kode program untuk demo aplikasi perbankan berbasis **Entity Framework Core (EF Core)** dan **SQL Server**.

---

## 1. Alur & Konsep Aplikasi (Banking Core)

Aplikasi ini mendemonstrasikan sistem penyimpanan data perbankan mikro. Alur utamanya mencakup:
1. **Inisialisasi Database**: EF Core mendeteksi model C# dan otomatis membuat database SQL Server (`MiniBankingDb`) lengkap dengan tabel dan relasi yang sesuai (menggunakan Fluent API).
2. **Seeding**: Mengisi data awal nasabah (Customer) dan rekening (Account).
3. **Change Tracking**: Menunjukkan bagaimana EF Core melacak perubahan properti objek di memori untuk di-update secara otomatis ke database, serta keuntungan menggunakan `.AsNoTracking()` untuk baca-saja.
4. **Optimasi Query**:
   - **Projection (Proyeksi)**: Hanya memanggil kolom-kolom yang diperlukan saja ke DTO (menghindari *over-fetching*).
   - **Pagination (Halaman)**: Membatasi baris data yang ditarik untuk mutasi saldo menggunakan `.Skip()` dan `.Take()`.
5. **Database Transaction (Atomicity)**: Memastikan transfer saldo dari Rekening A ke Rekening B didebit dan dikredit secara utuh. Jika terjadi kegagalan (misalnya saldo tidak cukup atau server mati di tengah proses), sistem akan melakukan **Rollback** agar ledger tetap seimbang dan saldo tidak berkurang secara sepihak.
6. **Idempotensi**: Mencegah proses debit berganda jika klien menekan tombol kirim dua kali (*double-click*) pada transaksi transfer yang sama.

---

## 2. Langkah Pembuatan Proyek di Visual Studio (2022 / 2025 / 2026)

Ikuti langkah-langkah di bawah ini untuk membuat dan menjalankan proyek dari nol di Visual Studio:

### Langkah 2.1: Membuat Project C# Baru
1. Buka **Visual Studio** Anda.
2. Klik tombol **Create a new project** di halaman awal.
3. Di kotak pencarian, ketik `Console`.
4. Pilih **Console App** (pilih ikon dengan bahasa C#, Windows, Console). Klik **Next**.
5. Atur nama proyek: `BankingEfCore`.
6. Tentukan folder penyimpanan Anda. Klik **Next**.
7. Pilih framework **.NET 10.0** (atau .NET 8.0 / .NET 9.0 LTS).
8. Klik **Create**. Visual Studio akan membuat struktur proyek konsol dasar.

### Langkah 2.2: Menginstal NuGet Packages (EF Core & SQL Server Driver)
Kita memerlukan driver SQL Server agar EF Core dapat terhubung ke SQL Server LocalDB bawaan Visual Studio.
1. Di Visual Studio, buka menu **Tools** > **NuGet Package Manager** > **Package Manager Console**.
2. Jalankan perintah berikut untuk menginstal EF Core SQL Server Provider:
   ```powershell
   Install-Package Microsoft.EntityFrameworkCore.SqlServer
   ```
3. Jalankan perintah berikut untuk menginstal tooling migrasi EF Core:
   ```powershell
   Install-Package Microsoft.EntityFrameworkCore.Design
   ```

### Langkah 2.3: Membuat Struktur Folder dan File
Di panel **Solution Explorer** (sebelah kanan Visual Studio), buat folder-folder berikut pada proyek Anda:
1. Klik kanan pada nama proyek `BankingEfCore` > **Add** > **New Folder**, beri nama `Models`.
2. Klik kanan proyek > **Add** > **New Folder**, beri nama `Persistence`.
3. Klik kanan proyek > **Add** > **New Folder**, beri nama `Services`.

Lalu, buatlah file C# baru di masing-masing folder tersebut:
- Di folder `Models`, klik kanan > **Add** > **Class**, beri nama `Entities.cs`.
- Di folder `Persistence`, klik kanan > **Add** > **Class**, beri nama `BankingDbContext.cs`.
- Di folder `Services`, klik kanan > **Add** > **Class**, beri nama `BankingService.cs`.

### Langkah 2.4: Menyalin Kode Program
Salin isi kode program berikut ke dalam masing-masing file yang telah dibuat (atau gunakan kode yang sudah saya buatkan di workspace Anda):
1. **Domain Model**: `Models/Entities.cs` -> [Entities.cs](file:///d:/botcamp%20.net/pertemuan%203/Models/Entities.cs)
2. **DbContext**: `Persistence/BankingDbContext.cs` -> [BankingDbContext.cs](file:///d:/botcamp%20.net/pertemuan%203/Persistence/BankingDbContext.cs)
3. **Logika Bisnis & Query**: `Services/BankingService.cs` -> [BankingService.cs](file:///d:/botcamp%20.net/pertemuan%203/Services/BankingService.cs)
4. **Main Program**: `Program.cs` -> [Program.cs](file:///d:/botcamp%20.net/pertemuan%203/Program.cs)

---

## 3. Penjelasan Kode & Konsep EF Core Penting

### A. Tipe Data Decimal untuk Saldo & Uang
Pada file [BankingDbContext.cs](file:///d:/botcamp%20.net/pertemuan%203/Persistence/BankingDbContext.cs#L66-L68), kita mendefinisikan tipe data kolom saldo sebagai `decimal(18, 2)`:
```csharp
entity.Property(a => a.Balance)
      .HasColumnType("decimal(18,2)")
      .IsRequired();
```
> [!IMPORTANT]
> Mengapa bukan `float` atau `double`? Tipe `float` dan `double` menggunakan representasi biner floating-point yang tidak presisi (dapat menyebabkan pembulatan salah seperti `0.1 + 0.2 = 0.30000000000000004`). Dalam perbankan, selisih 1 rupiah pun tidak boleh terjadi. Tipe `decimal` menjamin presisi 100% untuk bilangan desimal berbasis 10.

### B. Konkurensi Optimis (Optimistic Concurrency)
Pada file [Entities.cs](file:///d:/botcamp%20.net/pertemuan%203/Models/Entities.cs#L45) dan dipetakan di [BankingDbContext.cs](file:///d:/botcamp%20.net/pertemuan%203/Persistence/BankingDbContext.cs#L76-L79):
```csharp
entity.Property(a => a.RowVersion)
      .IsRowVersion()
      .IsConcurrencyToken();
```
- Properti `RowVersion` dipetakan ke tipe data `rowversion` di SQL Server.
- Setiap kali baris diubah, SQL Server otomatis mengubah nilai byte array ini.
- Jika ada dua proses bersamaan yang mencoba mengupdate saldo akun yang sama, EF Core akan mendeteksi perbedaan nilai `RowVersion` asal dan melemparkan `DbUpdateConcurrencyException`. Ini mencegah masalah **Lost Updates** (saldo tertimpa secara salah).

### C. Change Tracking vs AsNoTracking
Di EF Core, setiap data yang Anda ambil dari database secara default akan "dilacak" statusnya (apakah datanya Unchanged, Modified, Added, atau Deleted).
- **Tracking**: Berguna saat kita ingin memperbarui data. Kita tinggal mengubah nilai properti C#, lalu memanggil `await db.SaveChangesAsync()`. EF Core akan mencari tahu sendiri kolom mana yang diubah dan membuat query `UPDATE`. (Lihat demo di [Program.cs](file:///d:/botcamp%20.net/pertemuan%203/Program.cs#L44-L63)).
- **AsNoTracking**: Berguna untuk query yang hanya menampilkan data (baca-saja). EF Core akan mengabaikan proses pelacakan di memori, sehingga performa jauh lebih cepat dan konsumsi RAM server menjadi sangat rendah. (Lihat implementasi di [BankingService.cs](file:///d:/botcamp%20.net/pertemuan%203/Services/BankingService.cs#L30-L38)).

### D. Menghindari Over-fetching dengan Proyeksi (Projection)
Membaca seluruh kolom dari database ke memori aplikasi disebut *Over-fetching*. Jika tabel Anda memiliki 30 kolom dan Anda hanya butuh 3 kolom saja untuk ditampilkan, Anda membuang bandwidth jaringan.
Kita menggunakan Proyeksi LINQ `.Select()` di [BankingService.cs](file:///d:/botcamp%20.net/pertemuan%203/Services/BankingService.cs#L49-L59) untuk mengatasi hal ini:
```csharp
return await _context.Accounts
    .Select(a => new AccountSummaryDto(
        a.AccountNumber,
        a.Customer.Name,
        a.Balance,
        a.Status
    ))
    .ToListAsync();
```
Query SQL yang dihasilkan EF Core akan teroptimasi dan hanya melakukan query pada kolom `AccountNumber`, `Name`, `Balance`, dan `Status` saja.

### E. Batas Transaksi Eksplisit (Transaction Boundary)
Untuk menjaga konsistensi keuangan, operasi mutasi saldo harus bersifat **Atomik** (seluruh perintah berhasil, atau tidak sama sekali).
Pada [BankingService.cs](file:///d:/botcamp%20.net/pertemuan%203/Services/BankingService.cs#L98-L194), kita menggunakan transaksi eksplisit:
```csharp
// Memulai transaksi
using var transaction = await _context.Database.BeginTransactionAsync();
try
{
    // ... Kurangi saldo A ...
    // ... Tambah saldo B ...
    // ... Catat log transfer ...
    // ... Catat ledger mutasi debit & credit ...
    
    await _context.SaveChangesAsync();
    
    // Commit transaksi ke database jika tidak ada error
    await transaction.CommitAsync();
}
catch
{
    // Batalkan seluruh perubahan jika terjadi error di tengah jalan
    await transaction.RollbackAsync();
}
```
Jika saldo A berhasil dikurangi, tetapi mati lampu atau ada error saat mencoba menambah saldo B, maka operasi debit pada akun A akan otomatis dibatalkan (**Rollback**). Saldo A tidak akan berkurang, menjaga integritas data keuangan.
