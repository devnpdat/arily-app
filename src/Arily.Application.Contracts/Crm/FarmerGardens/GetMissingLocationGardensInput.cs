using System;
using Volo.Abp.Application.Dtos;

namespace Arily.Crm.FarmerGardens;

public class GetMissingLocationGardensInput : PagedResultRequestDto
{
    public Guid? ProductCategoryId { get; set; }
}
