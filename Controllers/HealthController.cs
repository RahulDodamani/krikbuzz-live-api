using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KrikbuzzLive.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class HealthController : ControllerBase
    {
        [HttpGet]
        public IActionResult GetHealth() => Ok(new { status = "ok" });
    }
}
