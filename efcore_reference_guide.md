# Panduan Lengkap EF Core: Komponen, Entitas, dan Kamus Metode Query

Dokumen ini disusun sebagai panduan referensi lengkap mengenai konsep dasar, komponen arsitektur, definisi entitas, serta kamus metode query di **Entity Framework Core (EF Core)**.

---

## 1. Komponen Utama Entity Framework Core

EF Core adalah ORM (*Object-Relational Mapper*) yang memungkinkan developer .NET berinteraksi dengan database menggunakan objek C#, tanpa perlu menulis kueri SQL manual untuk operasi dasar.

Berikut adalah komponen-komponen penyusun EF Core dan interaksinya:

```mermaid
graph TD
    App[Aplikasi C#] -->|1. Panggil Query/Simpan| DBContext[DbContext]
    DBContext -->|Mengelola| DbSet[DbSet<TEntity>]
    DBContext -->|Melacak Perubahan| Tracker[Change Tracker]
    DBContext -->|Menerjemahkan LINQ ke SQL| Provider[Database Provider e.g. SQL Server]
    Provider -->|2. Kirim SQL Command| SQL[Database SQL Server / SQLite]
```

### Penjelasan Komponen:
1. **`DbContext`**
   * **Pengertian**: Jantung utama dari EF Core. Representasi dari sesi koneksi ke database.
   * **Fungsi**: Mengonfigurasi koneksi database, mengelola transaksi, memetakan model C# ke tabel, dan menyimpan perubahan (`SaveChanges`).
2. **`DbSet<TEntity>`**
   * **Pengertian**: Kumpulan entitas bertipe `TEntity` yang dipetakan ke baris-baris dalam satu tabel database tertentu.
   * **Fungsi**: Tempat dimulainya query pencarian data (`db.Accounts.Where(...)`) dan penambahan data (`db.Accounts.Add(...)`).
3. **`Change Tracker`**
   * **Pengertian**: Mekanisme pelacakan internal di dalam memori `DbContext`.
   * **Fungsi**: Memantau apakah entitas yang telah diambil dari database mengalami perubahan properti. Ketika `SaveChanges()` dipanggil, EF Core membaca status dari Change Tracker untuk menentukan perintah SQL (`INSERT`, `UPDATE`, atau `DELETE`) yang harus dikirim ke database.
4. **`Database Providers`**
   * **Pengertian**: Library/driver khusus untuk DBMS tertentu (misal: `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Sqlite`).
   * **Fungsi**: Menerjemahkan query C# LINQ menjadi dialek SQL yang sesuai dengan DBMS target (SQL Server, SQLite, PostgreSQL, dll).
5. **`Migrations`**
   * **Pengertian**: Fitur pelacak versi untuk skema database.
   * **Fungsi**: Menerjemahkan perubahan model C# (menambah properti, relasi baru) menjadi file script migrasi SQL untuk memperbarui struktur database tanpa merusak data yang sudah ada.

---

## 2. Apa itu "Entity"?

Dalam konteks EF Core, **Entity (Entitas)** adalah kelas C# biasa (sering disebut *POCO - Plain Old CLR Object*) yang dipetakan secara langsung ke skema tabel di database. 

### Karakteristik Penting sebuah Entitas:
* **Memiliki Identitas (Key)**: Wajib memiliki properti pengenal unik (Primary Key) seperti `Id` atau `AccountNumber`.
* **Properti Kolom**: Properti tipe data primitif seperti `string Name`, `decimal Balance`, dan `DateTime CreatedAt` dipetakan menjadi kolom-kolom tabel database.
* **Properti Navigasi (Relationship)**: Properti yang menghubungkan satu entitas dengan entitas lainnya. Properti ini tidak dipetakan ke kolom biasa, melainkan menunjukkan relasi database:
  - **Reference Navigation**: Menghubungkan ke satu objek tunggal (misal: properti `Customer Customer` pada entitas `Account` menunjukkan relasi Many-to-One).
  - **Collection Navigation**: Menghubungkan ke banyak objek (misal: properti `ICollection<Account> Accounts` pada entitas `Customer` menunjukkan relasi One-to-Many).
* **State (Status Entitas)**: EF Core melacak siklus hidup entitas di memori dengan 5 status berikut:
  1. `Detached`: Entitas baru dibuat dan belum dimasukkan ke DbContext, atau di-load menggunakan `AsNoTracking()`.
  2. `Unchanged`: Data ada di database, sudah di-load ke aplikasi, dan belum diubah.
  3. `Added`: Data baru ditambahkan ke DbContext (akan dijalankan perintah `INSERT` saat `SaveChanges`).
  4. `Modified`: Data yang ada di memori diubah nilainya (akan dijalankan perintah `UPDATE` saat `SaveChanges`).
  5. `Deleted`: Data ditandai untuk dihapus (akan dijalankan perintah `DELETE` saat `SaveChanges`).

---

## 3. Kamus Metode Query EF Core & Contoh Penerapan

Metode-metode LINQ asinkron (`Async`) di bawah ini mengeksekusi query dan berinteraksi langsung dengan database.

### A. Kategori: Pencarian Satu Baris Data (Single Row Retrieval)

#### 1. `SingleAsync`
* **Definisi**: Mencari satu baris data. **Wajib ada tepat satu**.
* **Error**: Throw exception jika data tidak ditemukan (0) ATAU jika ditemukan lebih dari satu (>1).
* **SQL**: Menghasilkan query `SELECT TOP(2)...` (EF Core mengambil 2 data untuk memverifikasi keunikan data).
* **Contoh**:
  ```csharp
  // Mencari rekening Budi. Budi harus ada dan nomor rekening harus unik.
  var account = await db.Accounts.SingleAsync(a => a.AccountNumber == "1000000001");
  ```

#### 2. `SingleOrDefaultAsync`
* **Definisi**: Mencari satu baris data. **Boleh tidak ada (mengembalikan `null`)**, tetapi jika ada **harus unik (maksimal 1)**.
* **Error**: Throw exception hanya jika ditemukan lebih dari satu (>1).
* **Contoh**:
  ```csharp
  // Mengecek keunikan request transfer dari client
  var request = await db.IdempotencyRecords
      .SingleOrDefaultAsync(r => r.IdempotencyKey == "TRF-ID-999");
      
  if (request == null) {
      // Boleh lanjut proses (belum pernah dicoba sebelumnya)
  }
  ```

#### 3. `FirstAsync`
* **Definisi**: Mengambil data **pertama** yang cocok dengan kriteria. **Wajib ada minimal satu**.
* **Error**: Throw exception jika data tidak ditemukan (0).
* **SQL**: Menghasilkan query `SELECT TOP(1)...`.
* **Contoh**:
  ```csharp
  // Mengambil mutasi pertama (terlama) milik suatu rekening
  var oldestLedger = await db.LedgerEntries
      .OrderBy(l => l.CreatedAt)
      .FirstAsync(l => l.Account.AccountNumber == "1000000001");
  ```

#### 4. `FirstOrDefaultAsync`
* **Definisi**: Mengambil data **pertama** yang cocok. **Boleh kosong** (mengembalikan `null`).
* **Contoh**:
  ```csharp
  // Mengambil mutasi terbaru milik rekening
  var latestLedger = await db.LedgerEntries
      .OrderByDescending(l => l.CreatedAt)
      .FirstOrDefaultAsync(l => l.Account.AccountNumber == "1000000001");
  ```

#### 5. `FindAsync`
* **Definisi**: Mencari data berdasarkan Primary Key.
* **Kelebihan**: Sangat efisien karena mencari di memori lokal (*Change Tracker*) terlebih dahulu sebelum menyentuh database.
* **Contoh**:
  ```csharp
  // Mencari Customer dengan Guid Id.
  Guid customerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
  var customer = await db.Customers.FindAsync(customerId);
  ```

---

### B. Kategori: Pengambilan Banyak Data (Collection Retrieval)

#### 6. `ToListAsync`
* **Definisi**: Mengeksekusi query dan menampung seluruh hasilnya ke dalam memori berupa `List<T>`.
* **SQL**: Menghasilkan query `SELECT ...` untuk mengambil semua baris yang cocok.
* **Contoh**:
  ```csharp
  // Mengambil seluruh riwayat transfer sukses
  var successTransfers = await db.Transfers
      .Where(t => t.Status == "SUCCESS")
      .ToListAsync();
  ```

---

### C. Kategori: Pemeriksaan Kondisi (Conditional Check)

#### 7. `AnyAsync`
* **Definisi**: Memeriksa apakah ada **minimal 1 baris** data yang memenuhi kriteria. Mengembalikan `bool`.
* **Kelebihan**: Sangat cepat karena database SQL hanya mengembalikan status eksistensi tanpa mengirim isi baris data ke aplikasi.
* **SQL**: Menerjemahkan query ke SQL `EXISTS`.
* **Contoh**:
  ```csharp
  // Mengecek apakah email sudah dipakai oleh customer lain
  bool isEmailTaken = await db.Customers.AnyAsync(c => c.Email == "budi@banklocal.com");
  ```

#### 8. `AllAsync`
* **Definisi**: Memeriksa apakah **seluruh baris data** memenuhi kriteria. Mengembalikan `bool`.
* **Contoh**:
  ```csharp
  // Memeriksa apakah semua akun milik nasabah tertentu dalam keadaan aktif
  bool allAccountsActive = await db.Accounts
      .Where(a => a.CustomerId == customerId)
      .AllAsync(a => a.Status == "ACTIVE");
  ```

---

### D. Kategori: Optimasi dan Performa (Optimization)

#### 9. `AsNoTracking`
* **Definisi**: Menginstruksikan EF Core agar tidak melacak entitas hasil query di memori Change Tracker.
* **Kelebihan**: Menghemat memori dan meningkatkan performa pada skenario baca-saja (*Read-Only*).
* **Contoh**:
  ```csharp
  var activeAccounts = await db.Accounts
      .AsNoTracking()
      .Where(a => a.Status == "ACTIVE")
      .ToListAsync();
  ```

#### 10. `Select` (Projection / Proyeksi)
* **Definisi**: Memilih hanya kolom/properti tertentu saja untuk dikembalikan (dipetakan ke DTO/ViewModel).
* **Kelebihan**: Mencegah *over-fetching* (pengambilan data berlebih).
* **SQL**: SQL SELECT hanya akan menyertakan kolom yang ditulis di dalam fungsi `Select`.
* **Contoh**:
  ```csharp
  var customerNames = await db.Customers
      .Select(c => new { c.Id, c.Name }) // Hanya menarik ID dan Nama saja dari SQL Server
      .ToListAsync();
  ```

#### 11. `Skip` & `Take` (Pagination / Halaman)
* **Definisi**: `Skip(n)` melompati `n` baris pertama, `Take(y)` mengambil sebanyak `y` baris berikutnya.
* **SQL**: Diterjemahkan menjadi clause `OFFSET` dan `FETCH NEXT / LIMIT` di database.
* **Contoh**:
  ```csharp
  int pageSize = 10;
  int pageNumber = 2; // Halaman kedua
  
  var ledgerHistory = await db.LedgerEntries
      .OrderByDescending(l => l.CreatedAt)
      .Skip((pageNumber - 1) * pageSize) // Melewati 10 mutasi teratas
      .Take(pageSize)                    // Mengambil 10 mutasi berikutnya
      .ToListAsync();
  ```

---

### E. Kategori: Perhitungan dan Statistik (Aggregation)

#### 12. `CountAsync`
* **Definisi**: Menghitung total baris data di database.
* **SQL**: Menerjemahkan ke query `SELECT COUNT(*)...`.
* **Contoh**:
  ```csharp
  int blockedAccountsCount = await db.Accounts.CountAsync(a => a.Status == "BLOCKED");
  ```

#### 13. `SumAsync`
* **Definisi**: Menjumlahkan total nilai angka pada kolom tertentu.
* **SQL**: Menerjemahkan ke query `SELECT SUM(Column)...`.
* **Contoh**:
  ```csharp
  decimal totalAsset = await db.Accounts.SumAsync(a => a.Balance);
  ```
