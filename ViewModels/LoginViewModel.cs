// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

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
