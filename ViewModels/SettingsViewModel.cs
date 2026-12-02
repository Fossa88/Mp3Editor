// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.ViewModels;

// What the Settings pop-up shows. Add new settings here as properties.
public class SettingsViewModel
{
    public string Username { get; set; } = "";
    public bool IsDarkMode { get; set; }
    public bool IsAiFillOn { get; set; } = true;   // "Fill in details with AI" (on unless turned off)
}
