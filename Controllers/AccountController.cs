// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using Microsoft.AspNetCore.Mvc;
using Mp3Editor.ViewModels;

namespace Mp3Editor.Controllers;

public class AccountController : Controller
{
    [HttpGet]
    public IActionResult Login() => View("Auth", new LoginViewModel());

    [HttpGet]
    public IActionResult Register() => View("Auth", new LoginViewModel { IsRegister = true });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Submit(LoginViewModel model)
    {
        // Empty fields -> same form again with "Please enter your information"
        if (!ModelState.IsValid)
            return View("Auth", model);

        // Prototype only: any email + password is accepted (swap for Identity later)
        HttpContext.Session.SetString("Email", model.Email!);
        return RedirectToAction("Upload", "Song");
    }

    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Index", "Home");
    }
}
