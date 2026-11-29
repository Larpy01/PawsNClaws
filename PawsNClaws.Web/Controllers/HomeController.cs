using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;
using System.Diagnostics;

namespace PawsNClaws.Web.Controllers
{
    public class HomeController(IConfiguration configuration, ILogger<HomeController> logger) : Controller
    {
        public async Task<IActionResult> Index(CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("CloudConnection")))
                return View(Array.Empty<WebsiteProduct>());
            using var previewDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            previewDeadline.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                var db = HttpContext.RequestServices.GetRequiredService<CloudDbContext>();
                var featured = await db.WebsiteProducts.AsNoTracking().Where(product => product.AvailableQuantity > 0)
                    .OrderBy(product => product.Name).ThenBy(product => product.Id).Take(3).ToListAsync(previewDeadline.Token);
                return View(featured);
            }
            catch (Microsoft.Data.SqlClient.SqlException exception)
            {
                logger.LogWarning("The storefront could not load featured products. SQL error {Number}.", exception.Number);
                return View(Array.Empty<WebsiteProduct>());
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && previewDeadline.IsCancellationRequested)
            {
                return View(Array.Empty<WebsiteProduct>());
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
