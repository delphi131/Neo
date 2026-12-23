using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages.Translator;

public class IndexModel(TranslatorService translator) : PageModel
{
    public bool Configured { get; set; }
    public string? Error { get; set; }

    public void OnGet() => Configured = translator.IsConfigured;

    public async Task<IActionResult> OnPostKeyAsync(string? apiKey, bool eu)
    {
        try
        {
            await translator.SaveKeyAsync(apiKey, eu);
            return Redirect("/traduttore");
        }
        catch (TranslatorException e)
        {
            Error = e.Message;
            Configured = translator.IsConfigured;
            return Page();
        }
    }
}
