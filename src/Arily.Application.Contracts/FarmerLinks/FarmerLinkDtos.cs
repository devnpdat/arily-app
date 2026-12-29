using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.FarmerLinks;

public class IssueFarmerAccessLinkInput
{
    [Required]
    public Guid ClientRequestId { get; set; }

    /// <summary>Số ngày hiệu lực, 1..30. Bỏ trống = 7 ngày.</summary>
    [Range(1, 30)]
    public int? ValidDays { get; set; }
}

public class IssueFarmerAccessLinkResult
{
    public Guid Id { get; set; }
    public string TokenPrefix { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Url đầy đủ, chỉ có ở lần cấp đầu tiên. Gọi lại idempotent thì null.</summary>
    public string? Url { get; set; }
}

public class RevokeFarmerAccessLinkInput
{
    [StringLength(256)]
    public string? Reason { get; set; }
}

public class FarmerAccessLinkDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public string TokenPrefix { get; set; } = null!;
    public FarmerLinkScope Scope { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public Guid? IssuedByUserId { get; set; }
    public int AccessCount { get; set; }
    public DateTime? LastAccessAt { get; set; }
    public DateTime CreationTime { get; set; }
    public bool IsActive { get; set; }
}

public class PortalLedgerRow
{
    public DateTime Date { get; set; }
    public FarmerDebtLedgerType Kind { get; set; }
    public string KindLabel { get; set; } = null!;
    public string? Ref { get; set; }
    public decimal AmountVnd { get; set; }
    public decimal BalanceAfterVnd { get; set; }
}

/// <summary>Ai nợ ai. Quy ước sổ: số dư dương = thương lái còn nợ nông dân.</summary>
public enum FarmerBalanceDirection
{
    Settled = 0,
    TraderOwesFarmer = 1,
    FarmerOwesTrader = 2
}

public class FarmerPortalViewModel
{
    public string DisplayName { get; set; } = null!;
    public string MaskedPhone { get; set; } = null!;

    /// <summary>Số dư có dấu theo quy ước sổ (dương = thương lái nợ nông dân).</summary>
    public decimal BalanceVnd { get; set; }

    /// <summary>Do app service tính từ BalanceVnd; renderer chỉ hiển thị.</summary>
    public FarmerBalanceDirection BalanceDirection { get; set; }

    public static FarmerBalanceDirection DirectionOf(decimal balanceVnd) => balanceVnd switch
    {
        > 0 => FarmerBalanceDirection.TraderOwesFarmer,
        < 0 => FarmerBalanceDirection.FarmerOwesTrader,
        _ => FarmerBalanceDirection.Settled
    };

    public DateTime AsOf { get; set; }
    public List<PortalLedgerRow> Rows { get; set; } = new();
    public string? NextCursor { get; set; }
}

public class FarmerPortalResult
{
    public FarmerLinkAccessResult Status { get; set; }

    /// <summary>Chỉ có khi Status = Ok.</summary>
    public FarmerPortalViewModel? Model { get; set; }
}
