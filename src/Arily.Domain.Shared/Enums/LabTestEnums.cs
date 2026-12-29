namespace Arily.Enums;

/// <summary>Chất được kiểm nghiệm trên lô (P3-08).</summary>
public enum LabAnalyte
{
    Cadmium = 1,
    AuramineO = 2,
    PesticideResidue = 3,
    Other = 9
}

/// <summary>Kết luận của một phiếu kiểm nghiệm.</summary>
public enum LabTestResult
{
    Pass = 1,
    Fail = 2
}
