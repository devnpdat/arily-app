namespace Arily.Enums;

public enum FarmerDebtLedgerType
{
    Purchase = 1,
    Advance = 2,
    LossAdjustment = 3,
    Payment = 4,
    Return = 5,

    /// <summary>Dòng đảo sổ khi xoá chứng từ gốc (Amount = -Amount gốc)</summary>
    Reversal = 6,

    /// <summary>Điều chỉnh tăng công nợ phải trả nông dân khi khiếu nại được chấp nhận (dấu DƯƠNG, cùng chiều Purchase)</summary>
    DisputeAdjustment = 7
}

public enum CustomerDebtLedgerType
{
    Sale = 1,
    Receipt = 2,
    Discount = 3,
    Return = 4
}
