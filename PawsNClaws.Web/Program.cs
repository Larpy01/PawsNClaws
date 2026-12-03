using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Services;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment() && OperatingSystem.IsWindows())
{
    var keys = new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "obj", "DevelopmentKeys"));
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(keys)
        .ProtectKeysWithDpapi();
}

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add(new ResponseCacheAttribute { NoStore = true, Location = ResponseCacheLocation.None });
});
builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "PawsNClaws.Web.Cart";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(2);
});
builder.Services.AddDbContext<CloudDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("CloudConnection");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Configure ConnectionStrings__CloudConnection for PawsNClaws.Web.");

    options.UseSqlServer(connectionString);
});
builder.Services.AddIdentity<CloudApplicationUser, IdentityRole<Guid>>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 8;
})
    .AddEntityFrameworkStores<CloudDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "PawsNClaws.Web.Customer";
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/Login";
});
builder.Services.AddScoped<CustomerPortal>();
builder.Services.AddScoped<CustomerProfileService>();
builder.Services.AddScoped<PickupOrders>();
builder.Services.AddScoped<StorefrontCatalog>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseSession();

app.MapStaticAssets().ShortCircuit();

app.MapControllers().WithStaticAssets();
app.MapDefaultControllerRoute();


app.Run();
