using System.Threading.Tasks;
using Arily.Plans;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Volo.Abp.Auditing;

namespace Arily.Controllers.Plans;

/// <summary>Đăng ký tenant công khai (W-15). Tắt mặc định (App:Signup:Enabled=false → 404). Rate limit theo IP: App:Signup:RateLimitPerMinute.</summary>
[ApiController]
[AllowAnonymous]
[DisableAuditing]
[EnableRateLimiting(PolicyName)]
[Route("api/app/signup")]
public class SignupController : ArilyController
{
    public const string PolicyName = "signup";

    private readonly ISignupAppService _appService;
    private readonly IConfiguration _configuration;

    public SignupController(ISignupAppService appService, IConfiguration configuration)
    {
        _appService = appService;
        _configuration = configuration;
    }

    [HttpPost]
    public async Task<IActionResult> SignupAsync([FromBody] SignupInput input)
    {
        if (!bool.TryParse(_configuration["App:Signup:Enabled"], out var enabled) || !enabled)
            return NotFound();

        return Ok(await _appService.SignupAsync(input));
    }
}
