using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;
using System.Diagnostics;

namespace PawsNClaws.Web.Controllers
{
    public class HomeController(IConfiguration configuration, ILogger<HomeController> logger) : Controller
    {
        public const string CookieNoticeName = "PawsNClaws.Web.CookieNotice";

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        public async Task<IActionResult> FeaturedProducts(CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("CloudConnection")))
                return PartialView("_FeaturedProducts", Array.Empty<WebsiteProduct>());
            var catalog = HttpContext.RequestServices.GetRequiredService<StorefrontCatalog>();
            using var previewDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            previewDeadline.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                return PartialView("_FeaturedProducts", await catalog.FeaturedAsync(previewDeadline.Token));
            }
            catch (Microsoft.Data.SqlClient.SqlException exception)
            {
                logger.LogWarning("The storefront could not load featured products. SQL error {Number}.", exception.Number);
                return PartialView("_FeaturedProducts", Array.Empty<WebsiteProduct>());
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && previewDeadline.IsCancellationRequested)
            {
                return PartialView("_FeaturedProducts", Array.Empty<WebsiteProduct>());
            }
            // SqlClient can report query cancellation as InvalidOperationException.
            catch (InvalidOperationException exception) when (!token.IsCancellationRequested &&
                previewDeadline.IsCancellationRequested && exception.Message == "Operation cancelled by user.")
            {
                return PartialView("_FeaturedProducts", Array.Empty<WebsiteProduct>());
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Terms() => View();

        [HttpGet]
        public IActionResult Refunds() => View();

        [HttpGet]
        public IActionResult Cookies() => View();

        [HttpGet]
        public IActionResult Contact() => View();

        [HttpPost]
        public IActionResult CookieNotice(bool dismiss, string? returnUrl)
        {
            var options = new CookieOptions
            {
                Path = "/",
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
                HttpOnly = true,
                IsEssential = true
            };
            if (dismiss)
            {
                options.MaxAge = TimeSpan.FromDays(180);
                Response.Cookies.Append(CookieNoticeName, "1", options);
            }
            else
                Response.Cookies.Delete(CookieNoticeName, options);

            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Cookies));
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
