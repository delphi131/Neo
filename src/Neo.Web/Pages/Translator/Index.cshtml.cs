using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages.Translator;

public class IndexModel(TranslatorService translator) : PageModel
{
    public string? Error { get; set; }
    /// <summary>Motore a cui si riferisce l'errore.</summary>
    public string? Provider { get; set; }

    public bool Has(string provider) => translator.IsConfigured(provider);

    public async Task<IActionResult> OnPostKeyAsync(string? provider, string? apiKey, string? region)
    {
        try
        {
            await translator.SaveKeyAsync(provider, apiKey, region);
            return Redirect("/traduttore#impostazioni");
        }
        catch (TranslatorException e)
        {
            (Error, Provider) = (e.Message, provider);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRemoveAsync(string? provider)
    {
        await translator.RemoveKeyAsync(provider);
        return Redirect("/traduttore#impostazioni");
    }
}
