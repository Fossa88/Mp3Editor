// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using Microsoft.AspNetCore.Mvc;

namespace Mp3Editor.Controllers;

public class HomeController : Controller
{
    // Home landing page and entry point for account or file-upload flows.
    public IActionResult Index()
    {
        return View();
    }
}
