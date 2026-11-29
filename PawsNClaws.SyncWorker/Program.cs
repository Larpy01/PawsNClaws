using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.SyncWorker;

var builder = Host.CreateApplicationBuilder(args);
var local = builder.Configuration.GetConnectionString("LocalConnection")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:LocalConnection on the sync host.");
var cloud = builder.Configuration.GetConnectionString("CloudConnection")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:CloudConnection on the sync host.");
builder.Services.AddDbContext<LocalDbContext>(options => options.UseSqlServer(local));
builder.Services.AddDbContext<CloudDbContext>(options => options.UseSqlServer(cloud));
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
