// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using Microsoft.AspNetCore.Mvc;

namespace Mp3Editor.Controllers;

public class HomeController : Controller
{
    // Home landing page: Log-in/Register
    // Also locked "Insert file" card
    public IActionResult Index()
    {
        if (HttpContext.Session.GetString("Username") != null)
            return RedirectToAction("Upload", "Song");

        return View();
    }
}
