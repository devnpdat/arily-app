using System;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.FarmerDebtLedgers;

/// <summary>Số dư công nợ hiện tại của 1 nông dân (RunningBalance của dòng sổ mới nhất).</summary>
public class FarmerDebtBalanceDto
{
    public Guid FarmerId { get; set; }
    public string? FarmerCode { get; set; }
    public string FarmerName { get; set; } = null!;
    public string? PhoneNumber { get; set; }
    public decimal Balance { get; set; }
    public DateTime LastTransactionDate { get; set; }
}

public class GetFarmerDebtBalanceListInput : PagedAndSortedResultRequestDto
{
    /// <summary>Tìm theo tên / mã / biệt danh nông dân, hoặc SĐT (khớp chính xác).</summary>
    public string? Filter { get; set; }

    /// <summary>true (mặc định) = chỉ nông dân có Balance &gt; 0.</summary>
    public bool OnlyOutstanding { get; set; } = true;
}

public class FarmerDebtBalanceListResultDto : PagedResultDto<FarmerDebtBalanceDto>
{
    /// <summary>Tổng Balance của MỌI dòng khớp bộ lọc (không chỉ trang hiện tại).</summary>
    public decimal TotalOutstanding { get; set; }

    public FarmerDebtBalanceListResultDto() { }

    public FarmerDebtBalanceListResultDto(long totalCount, System.Collections.Generic.IReadOnlyList<FarmerDebtBalanceDto> items, decimal totalOutstanding)
        : base(totalCount, items)
    {
        TotalOutstanding = totalOutstanding;
    }
}
