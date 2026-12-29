using System;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.FarmerPayments;

public class GetFarmerPaymentListInput : PagedAndSortedResultRequestDto
{
    public Guid? FarmerId { get; set; }
}
