using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Neo.Web.Pages;

public class IndexModel : PageModel
{
    public IActionResult OnGet() => Redirect("/giorno");
}
