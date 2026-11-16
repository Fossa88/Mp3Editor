// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using System.ComponentModel.DataAnnotations;

namespace Mp3Editor.ViewModels;

// What the Insert file form sends in (and gets back if there's an error)
public class UploadViewModel
{
    [Required(ErrorMessage = "Please select an .mp3, .png, .jpg or .wav file")]
    public IFormFile? File { get; set; }
}
