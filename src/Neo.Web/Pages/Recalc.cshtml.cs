using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class RecalcModel(TrainingService training) : PageModel
{
    public RecalcReport? Report { get; set; }
    public bool Fresh { get; set; }

    public async Task OnGetAsync() => Report = await training.LastReportAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        Report = await training.RecalculateAsync();
        Fresh = true;
        return Page();
    }
}
