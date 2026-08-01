# 📘 Panduan Lengkap Arsitektur, Alur Eksekusi, & Fungsi EF Core MiniBanking

Dokumen ini berisi dokumentasi komprehensif mengenai **struktur proyek, alur eksekusi aplikasi Blazor Server, cara kerja Entity Framework (EF) Core, konsep DTO (Data Transfer Object)**, serta penjelasan seluruh fungsi dan method di setiap folder.

---

## 📂 1. Penjelasan Struktur Folder & File Proyek

```text
d:\botcamp .net\pertemuan 3\
├── BankingEfCore.csproj              --> File konfigurasi proyek (.NET 10 Web App SDK)
├── Program.cs                        --> Entry point utama ASP.NET Core & Blazor Web App
├── appsettings.json                  --> Konfigurasi Connection String SQL Server
├── Models/
│   └── Entities.cs                   --> Model Entitas Domain (Customer, Account, Transfer, dll)
├── Persistence/
│   └── BankingDbContext.cs           --> EF Core DbContext & Konfigurasi Skema Fluent API
├── Services/
│   └── BankingService.cs             --> Business Logic Layer & Operasi EF Core (CRUD, Transfer, Projection)
├── Components/
│   ├── App.razor                     --> Root HTML Shell (Bootstrap 5 & HeadOutlet)
│   ├── Routes.razor                  --> Blazor Router untuk navigasi URL
│   ├── _Imports.razor                --> Import global namespace C# & Blazor
│   ├── Layout/
│   │   ├── MainLayout.razor          --> Layout utama aplikasi web (Sidebar + Body Container)
│   │   └── NavMenu.razor             --> Navigasi menu sidebar interaktif
│   └── Pages/
│       ├── Home.razor                --> Halaman Dashboard (Statistik Total & Ringkasan DTO)
│       ├── Customers.razor           --> Halaman CRUD Nasabah (Tambah, Edit, Hapus, List)
│       ├── Accounts.razor            --> Halaman CRUD Rekening (Buka Rekening, Top-Up, Status)
│       ├── Transfer.razor            --> Halaman Form Transaksi Transfer Dana Atomik
│       ├── Ledger.razor              --> Halaman Mutasi Saldo & Pagination Query
│       └── EfCoreDemo.razor          --> Halaman Log Viewer Simulasi 7 Fitur EF Core
```

---

## 🔄 2. Alur & Cara Kerja Aplikasi (Application Execution Flow)

```mermaid
sequenceDiagram
    autonumber
    actor User as 👤 User / Browser
    participant Blazor as 🎨 Blazor Server UI (Pages)
    participant Service as ⚙️ BankingService
    participant Factory as 🏭 IDbContextFactory
    participant DbContext as 🗄️ BankingDbContext
    participant SQL as 💾 SQL Server Database

    User->>Blazor: 1. Klik Tombol / Input Form (misal: Transfer Rp 500.000)
    Blazor->>Service: 2. Memanggil ExecuteTransferAsync(...)
    Service->>Factory: 3. CreateDbContextAsync()
    Factory-->>Service: 4. Mengembalikan DbContext Baru (Isolated Scope)
    Service->>DbContext: 5. BeginTransactionAsync() & Validasi Saldo
    Service->>DbContext: 6. Update Balance & Add Ledger / Audit Event
    DbContext->>SQL: 7. SaveChangesAsync() (Generasi Batch Query SQL)
    SQL-->>DbContext: 8. SQL Transaksi Di-Commit
    Service-->>Blazor: 9. Return true / Response Status
    Blazor-->>User: 10. Perbarui UI Real-time via SignalR WebSocket
```

### Tahapan Eksekusi:
1. **Inisialisasi Startup (`Program.cs`)**:
   - ASP.NET Core membaca `appsettings.json` dan mendaftarkan `AddDbContextFactory<BankingDbContext>()` serta `AddScoped<BankingService>()`.
   - Mengaktifkan **Blazor Interactive Server Components** (`AddInteractiveServerComponents()`).
   - Melakukan auto-seeding database (`EnsureCreatedAsync()`) saat server pertama kali dinyalakan.
2. **Koneksi Real-time SignalR**:
   - Komponen Blazor terhubung ke browser menggunakan **WebSocket (SignalR)**. Event `@onclick` atau Form submit dieksekusi secara cepat tanpa *full page reload*.
3. **Isolasi DbContext dengan `IDbContextFactory`**:
   - Setiap kali `BankingService` menjalankan operasi database, `IDbContextFactory` membuat instance `BankingDbContext` yang baru dan aman dari konflik *Change Tracker*.
4. **Respon Visual Interaktif**:
   - Setelah data tersimpan di SQL Server, komponen Blazor memperbarui state tampilan UI secara instan.

---

## ⚡ 3. Cara Kerja EF Core di Proyek Ini

### A. ORM Mapping & Fluent API (`BankingDbContext.cs`)
EF Core bertindak sebagai **Object-Relational Mapper (ORM)** yang memetakan objek C# ke tabel SQL Server:
- `Customer` $\rightarrow$ Tabel `Customers` (Primary Key: `Id`, Index Unik: `Email`).
- `Account` $\rightarrow$ Tabel `Accounts` (Primary Key: `Id`, Column Type: `decimal(18,2)` untuk presisi finansial, Index Unik: `AccountNumber`).
- `Concurrency Token`: Properti `RowVersion` dipetakan sebagai `rowversion` di SQL Server untuk mendeteksi *Optimistic Concurrency Control*.

### B. Change Tracking vs `AsNoTracking()`
- **Tracking (Default)**: Digunakan saat memperbarui data (Update/Delete). EF Core melacak perubahan properti entitas di memori dan menghasilkan perintah `UPDATE` / `DELETE` SQL otomatis saat `SaveChangesAsync()` dipanggil.
- **`AsNoTracking()`**: Digunakan pada query *read-only* (`GetAllCustomersAsync`, `GetAccountSummariesAsync`, `GetLedgerEntriesPagedAsync`). Mematikan overhead tracker sehingga **menghemat penggunaan RAM dan mempercepat eksekusi query**.

### C. Database Transaction Boundary & Atomicity (`ExecuteTransferAsync`)
Transfer dana menggunakan **`BeginTransactionAsync()`** untuk menjamin sifat **ACID (Atomicity, Consistency, Isolation, Durability)**:
- Pengurangan saldo pengirim (debit), penambahan saldo penerima (credit), pembuatan log transfer, pencatatan 2 mutasi ledger, dan audit log **harus sukses bersama**.
- Jika saldo tidak cukup atau koneksi terputus di tengah jalan, dipanggil **`transaction.RollbackAsync()`** sehingga data kembali utuh dan saldo pengirim tidak hilang.

### D. Proteksi Idempotensi (Idempotency Key)
Mencegah transfer ganda akibat pengguna mengeklik tombol transfer berkali-kali (*double click*):
- Setiap request transfer menyertakan `IdempotencyKey` unik.
- Jika key sudah pernah dicatat di tabel `IdempotencyRecords`, transfer kedua tidak akan mendebit ulang saldo.

### E. Pagination Query (`Skip` & `Take`)
Pada mutasi ledger (`GetLedgerEntriesPagedAsync`), EF Core menerjemahkan `.Skip((page-1)*pageSize).Take(pageSize)` menjadi perintah SQL:
```sql
SELECT ... FROM LedgerEntries
ORDER BY CreatedAt DESC
OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
```
Hal ini memastikan server hanya mengambil sejumlah baris yang diperlukan per halaman.

---

## 📦 4. Pengertian DTO (Data Transfer Object)

### Apa itu DTO?
**DTO (Data Transfer Object)** adalah objek sederhana yang dirancang khusus untuk memindahkan/mengirimkan data antar lapisan aplikasi (misal dari database ke UI). DTO hanya berisi properti data tanpa logika bisnis.

### Perbandingan: Entity vs DTO
| Fitur | Domain Entity (`Account`) | DTO (`AccountSummaryDto`) |
| :--- | :--- | :--- |
| **Tujuan** | Pemetaan tabel database & aturan bisnis | Transfer data ringan ke UI |
| **Jumlah Kolom** | Memuat *semua* kolom (termasuk FK, RowVersion, Navigasi) | Hanya kolom yang diperlukan oleh tampilan UI |
| **Performa Query** | Menghasilkan `SELECT *` (Over-fetching) | Menghasilkan `SELECT AccountNumber, Name, Balance, Status` |
| **Keamanan** | Berisiko mengekspos properti internal sensitif | Hanya mengekspos data publik yang diizinkan |

### Contoh Implementasi DTO di Proyek ini:
Di [BankingService.cs](file:///d:/botcamp%20.net/pertemuan%203/Services/BankingService.cs#L13):
```csharp
// Definisi DTO
public record AccountSummaryDto(string AccountNumber, string OwnerName, decimal Balance, string Status);

// Penggunaan DTO dengan SQL Projection
public async Task<List<AccountSummaryDto>> GetAccountSummariesAsync()
{
    using var context = await _dbFactory.CreateDbContextAsync();
    return await context.Accounts
        .AsNoTracking()
        .Select(a => new AccountSummaryDto(
            a.AccountNumber,
            a.Customer.Name, // EF Core otomatis melakukan SQL JOIN ke tabel Customers
            a.Balance,
            a.Status
        ))
        .ToListAsync();
}
```

---

## 🛠️ 5. Penjelasan Semua Fungsi & Method per Folder

### A. Folder `Models/` (`Entities.cs`)
- `Customer`: Representasi nasabah (`Id`, `Name`, `Email`, relasi `Accounts`).
- `Account`: Representasi rekening (`Id`, `CustomerId`, `AccountNumber`, `Balance`, `Status`, `RowVersion`).
- `Transfer`: Log transaksi transfer antar rekening (`SourceAccountId`, `DestinationAccountId`, `Amount`, `Status`, `IdempotencyKey`).
- `LedgerEntry`: Catatan mutasi saldo double-entry (`AccountId`, `Amount`, `Description`, `CreatedAt`).
- `IdempotencyRecord`: Catatan request untuk cegah duplikasi transfer (`IdempotencyKey`, `ResponseJson`).
- `AuditEvent`: Log jejak audit kepatuhan perbankan (`Actor`, `Action`, `Result`, `CorrelationId`).

---

### B. Folder `Persistence/` (`BankingDbContext.cs`)
- `BankingDbContext()` & `BankingDbContext(options)`: Constructor untuk EF Core Tools & ASP.NET Core DI.
- `OnConfiguring(optionsBuilder)`: Membaca connection string SQL Server dari `appsettings.json` & fallback LocalDB.
- `OnModelCreating(modelBuilder)`: Mengatur presisi decimal, index unik, cascade delete, dan data seed awal.

---

### C. Folder `Services/` (`BankingService.cs`)
- `GetAccountsReadOnlyAsync()`: Mengambil daftar akun dengan `AsNoTracking()` & Eager Loading `Include(Customer)`.
- `GetAccountSummariesAsync()`: Query proyeksi DTO ringkasan akun.
- `GetLedgerEntriesPagedAsync(accountNumber, page, pageSize)`: Query mutasi saldo dengan pagination `Skip` & `Take`.
- `ExecuteTransferAsync(...)`: Logika transfer dana atomik lengkap dengan `BeginTransactionAsync`, `RollbackAsync`, `RowVersion` concurrency check, idempotency, dan audit log.
- `CreateCustomerAsync(name, email)`: Menambah nasabah baru (`Customers.Add`).
- `GetAllCustomersAsync()`: Mengambil daftar nasabah (`AsNoTracking`).
- `UpdateCustomerAsync(id, name, email)`: Mengubah nama & email nasabah (`SaveChangesAsync`).
- `DeleteCustomerAsync(id)`: Menghapus nasabah (`Customers.Remove`).
- `CreateAccountAsync(customerId, accNum, initialBalance)`: Membuka rekening baru.
- `GetAllAccountsWithCustomerAsync()`: Mengambil semua rekening dengan data nasabah.
- `DepositBalanceAsync(accNum, amount)`: Top-Up saldo & otomatis menambah `LedgerEntry` mutasi masuk.
- `UpdateAccountStatusAsync(accNum, status)`: Mengubah status rekening (`ACTIVE`/`BLOCKED`/`CLOSED`).
- `DeleteAccountAsync(accNum)`: Menghapus rekening.

---

### D. Folder `Components/Pages/`
- **`Home.razor`**:
  - `OnInitializedAsync()`: Memuat statistik total nasabah, total rekening, total saldo, dan tabel DTO ringkasan.
  - `RefreshData()`: Memperbarui kartu statistik secara real-time.
- **`Customers.razor`**:
  - `LoadCustomers()`: Mengambil data nasabah.
  - `SaveCustomer()`: Memproses Form Modal Tambah / Edit Nasabah.
  - `DeleteCustomer(id)`: Memicu konfirmasi dan penghapusan nasabah.
- **`Accounts.razor`**:
  - `SaveNewAccount()`: Memproses pembukaan rekening baru.
  - `ProcessTopUp()`: Memproses setoran saldo rekening.
  - `ProcessStatusChange()`: Memproses perubahan status rekening.
- **`Transfer.razor`**:
  - `ExecuteTransfer()`: Mengirimkan request transfer dari form interaktif dan menampilkan notifikasi alert.
- **`Ledger.razor`**:
  - `LoadLedger()`: Memuat daftar mutasi rekening berdasarkan nomor rekening.
  - `NextPage()` & `PreviousPage()`: Navigasi tombol halaman pagination.
- **`EfCoreDemo.razor`**:
  - `RunDemos()`: Memicu eksekusi simulasi 7 fitur EF Core dan mencetak log SQL ke terminal log visual di web page.
