// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using Microsoft.AspNetCore.Mvc;
using Mp3Editor.Services;
using Mp3Editor.ViewModels;
using MySqlConnector;

namespace Mp3Editor.Controllers;

public class AccountController : Controller
{
    private readonly IAccountStore _accountStore;
    private readonly ILogger<AccountController> _logger;

    public AccountController(IAccountStore accountStore, ILogger<AccountController> logger)
    {
        _accountStore = accountStore;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Login() => View("Auth", new LoginViewModel());

    [HttpGet]
    public IActionResult Register() => View("Auth", new LoginViewModel { IsRegister = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        model.IsRegister = false;
        if (!ModelState.IsValid)
            return View("Auth", model);

        try
        {
            if (!await _accountStore.AuthenticateAsync(model.Username!, model.Password!, cancellationToken))
            {
                ModelState.AddModelError(string.Empty, "Invalid username or password.");
                return View("Auth", model);
            }
        }
        catch (MySqlException exception)
        {
            _logger.LogError(exception, "MySQL account authentication failed.");
            ModelState.AddModelError(string.Empty, "The account service is unavailable. Please try again later.");
            return View("Auth", model);
        }

        HttpContext.Session.SetString("Username", model.Username!);
        return RedirectToAction("Upload", "Song");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(LoginViewModel model, CancellationToken cancellationToken)
    {
        model.IsRegister = true;
        if (!ModelState.IsValid)
            return View("Auth", model);

        try
        {
            if (!await _accountStore.RegisterAsync(model.Username!, model.Password!, cancellationToken))
            {
                ModelState.AddModelError(nameof(model.Username), "That username is already registered.");
                return View("Auth", model);
            }
        }
        catch (MySqlException exception)
        {
            _logger.LogError(exception, "MySQL account registration failed.");
            ModelState.AddModelError(string.Empty, "The account service is unavailable. Please try again later.");
            return View("Auth", model);
        }

        HttpContext.Session.SetString("Username", model.Username!);
        return RedirectToAction("Upload", "Song");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Index", "Home");
    }
}
