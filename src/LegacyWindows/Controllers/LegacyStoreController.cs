using System.Web.Mvc;
using Aurora.LegacyRetail.Services;

namespace Aurora.LegacyRetail.Controllers
{
    /// <summary>
    /// ASP.NET MVC 5 controller exposed by the legacy Windows monolith.
    /// </summary>
    public class LegacyStoreController : Controller
    {
        private static readonly LegacyCatalogService CatalogService = new LegacyCatalogService();

        [HttpGet]
        public JsonResult Products()
        {
            return Json(CatalogService.GetProducts(), JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public JsonResult Product(string sku)
        {
            var item = CatalogService.GetProductBySku(sku);
            if (item == null)
            {
                Response.StatusCode = 404;
                return Json(new { error = "NotFound", sku }, JsonRequestBehavior.AllowGet);
            }

            return Json(item, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public JsonResult UpdatePrice(string sku, decimal price)
        {
            var updated = CatalogService.UpdateProductPrice(sku, price);
            return Json(updated);
        }
    }
}
