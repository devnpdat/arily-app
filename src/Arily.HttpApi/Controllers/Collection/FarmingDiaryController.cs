using System.Threading.Tasks;
using Arily.Collection.FarmingDiaries;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Content;

namespace Arily.Controllers.Collection;

[ApiController]
[Route("api/app/farming-diary")]
[Authorize(ArilyPermissions.FarmingDiary.Default)]
public class FarmingDiaryController : ArilyController
{
    private readonly IFarmingDiaryAppService _appService;

    public FarmingDiaryController(IFarmingDiaryAppService appService)
    {
        _appService = appService;
    }

    [HttpGet]
    public Task<PagedResultDto<FarmingDiaryEntryDto>> GetListAsync([FromQuery] GetFarmingDiaryListInput input)
        => _appService.GetListAsync(input);

    [HttpGet("export")]
    [Authorize(ArilyPermissions.FarmingDiary.Export)]
    public Task<IRemoteStreamContent> ExportAsync([FromQuery] ExportGrowingAreaRecordInput input)
        => _appService.ExportGrowingAreaRecordCsvAsync(input);
}
