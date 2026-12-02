// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.ComponentModel.DataAnnotations;

namespace Mp3Editor.ViewModels;

// What the Insert file form sends in (and gets back if there's an error)
public class UploadViewModel
{
    public const string FileTypesMessage = "Please select an MP3, MP4, PNG, JPG, or HEIF file.";

    [Required(ErrorMessage = FileTypesMessage)]
    public IFormFile? File { get; set; }
}
