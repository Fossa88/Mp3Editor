// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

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
