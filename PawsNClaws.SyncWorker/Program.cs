using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.SyncWorker;
using PawsNClaws.Infastructure.Features.Administration;

var builder = Host.CreateApplicationBuilder(args);
var local = builder.Configuration.GetConnectionString("LocalConnection")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:LocalConnection on the sync host.");
var cloud = builder.Configuration.GetConnectionString("CloudConnection")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:CloudConnection on the sync host.");
builder.Services.AddDbContext<LocalDbContext>(options => options.UseSqlServer(local));
builder.Services.AddDbContext<CloudDbContext>(options => options.UseSqlServer(cloud));
var oneSignal = new OneSignalOptions(builder.Configuration);
oneSignal.Validate();
builder.Services.AddSingleton(oneSignal);
var recoverySelectionSetting = builder.Configuration["Recovery:SelectionPath"];
if (!string.IsNullOrWhiteSpace(recoverySelectionSetting))
    builder.Services.AddSingleton(new RecoverySelectionPath(
        RecoverySelection.ResolvePath(recoverySelectionSetting, builder.Environment.ContentRootPath)));
builder.Services.AddHostedService<Worker>();
if (oneSignal.Enabled)
{
    builder.Services.AddSingleton(_ => new OneSignalBookingPushClient(
        new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 65_536 }, oneSignal));
    builder.Services.AddHostedService<BookingPushDispatcher>();
}

var host = builder.Build();
host.Run();
