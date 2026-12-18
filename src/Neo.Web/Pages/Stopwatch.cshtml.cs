using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class StopwatchModel(ExtraService extras) : PageModel
{
    public FreeActivity Activity { get; set; } = null!;

    public void OnGet(string key) => Activity = ExtraService.Find(key);

    public async Task<IActionResult> OnPostAsync(string key, DateTime? start, int minutes, string? km, int? rpe, int? feeling, string? notes)
    {
        var item = await extras.AddFreeAsync(new FreeWorkoutInput(key, start, minutes, Ui.ParseDecimal(km), rpe, feeling, notes));
        return Redirect($"/resoconto/voce/{item.Id}");
    }
}
