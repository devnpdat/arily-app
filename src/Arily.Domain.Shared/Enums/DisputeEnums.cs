namespace Arily.Enums;

/// <summary>Loại khoản trừ trên phiếu cân. Tare = bì.</summary>
public enum DeductionType
{
    Tare = 1,
    Impurity = 2,
    Moisture = 3,
    Loss = 4,
    Other = 9
}

public enum DisputeStatus
{
    Open = 0,
    InReview = 1,
    Resolved = 2,
    Reopened = 3,
    Withdrawn = 4
}

public enum DisputeOutcome
{
    None = 0,
    Accepted = 1,
    PartiallyAccepted = 2,
    Rejected = 3
}

public enum DisputeSubjectType
{
    WeighingTicket = 1,
    DeductionLine = 2,
    DebtLedgerEntry = 3,
    PurchaseOrder = 4
}

public enum DisputeReasonQuick
{
    WrongWeight = 1,
    WrongPrice = 2,
    WrongDeduction = 3,
    MissingMoney = 4,
    Other = 9
}

/// <summary>Nguồn của dòng trừ trên phiếu cân.</summary>
public enum DeductionLineSource
{
    Manual = 1,
    AutoImpurity = 2,
    AutoMoisture = 3
}

public enum DisputeEventType
{
    Created = 1,
    Assigned = 2,
    StatusChanged = 3,
    Note = 4,
    Resolved = 5,
    Reopened = 6,
    Overdue = 7,
    NotifiedTrader = 8,
    NotifiedFarmer = 9
}

public enum DisputeActorType
{
    Farmer = 1,
    User = 2,
    System = 3
}

/// <summary>Phản hồi của nông dân sau khi khiếu nại được xử lý.</summary>
public enum DisputeFarmerFeedback
{
    Ack = 1,
    NotAgree = 2
}
