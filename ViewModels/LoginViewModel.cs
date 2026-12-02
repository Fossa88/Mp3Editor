// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.ComponentModel.DataAnnotations;

namespace Mp3Editor.ViewModels;

public class LoginViewModel
{
    [Required, StringLength(100)]
    public string? Username { get; set; }

    [Required]
    public string? Password { get; set; }

    // Same form used for Log-in/Register
    public bool IsRegister { get; set; }
}
