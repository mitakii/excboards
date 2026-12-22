using Microsoft.AspNetCore.Mvc;

namespace excboards_api.Controllers;

[ApiController]
public class ErrorController : ControllerBase
{
    [Route("/error")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public IActionResult Error()
    {
        return Problem(title: "Internal Server Error", statusCode: 500);
    }
}