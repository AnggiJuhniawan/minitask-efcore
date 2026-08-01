using Microsoft.EntityFrameworkCore;
using BankingEfCore.Components;
using BankingEfCore.Persistence;
using BankingEfCore.Services;

var builder = WebApplication.CreateBuilder(args);

// Menambahkan layanan Razor Components & Interactive Server Mode (Blazor Server)
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Menambahkan DbContextFactory dan BankingService ke DI Container untuk Blazor Server
builder.Services.AddDbContextFactory<BankingDbContext>();
builder.Services.AddScoped<BankingService>();

var app = builder.Build();

// Otomatis membuat / memasukkan seed database jika belum ada saat startup
using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BankingDbContext>>();
    using var db = await dbFactory.CreateDbContextAsync();
    // Re-create database agar entitas baru (seperti Branch) otomatis dibuatkan tabelnya di SQL Server
    await db.Database.EnsureDeletedAsync();
    await db.Database.EnsureCreatedAsync();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
