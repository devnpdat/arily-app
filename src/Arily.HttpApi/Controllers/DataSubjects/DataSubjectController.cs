using System;
using System.Threading.Tasks;
using Arily.DataSubjects;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Content;

namespace Arily.Controllers.DataSubjects;

[ApiController]
[Route("api/app/data-subject")]
[Authorize(ArilyPermissions.DataSubject.Default)]
public class DataSubjectController : ArilyController
{
    private readonly IDataSubjectAppService _appService;

    public DataSubjectController(IDataSubjectAppService appService)
    {
        _appService = appService;
    }

    [HttpGet("farmers/{farmerId:guid}/export")]
    [Authorize(ArilyPermissions.DataSubject.Export)]
    public Task<IRemoteStreamContent> ExportAsync(Guid farmerId)
        => _appService.ExportAsync(farmerId);

    [HttpPost("farmers/{farmerId:guid}/anonymize")]
    [Authorize(ArilyPermissions.DataSubject.Anonymize)]
    public Task AnonymizeAsync(Guid farmerId, [FromBody] AnonymizeFarmerInput input)
        => _appService.AnonymizeAsync(farmerId, input);
}
