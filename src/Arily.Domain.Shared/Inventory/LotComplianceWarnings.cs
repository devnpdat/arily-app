namespace Arily.Inventory;

/// <summary>Mã cảnh báo tuân thủ của lô xuất khẩu (tính lúc đọc, không lưu).</summary>
public static class LotComplianceWarnings
{
    public const string MissingGrowingAreaCode = "MissingGrowingAreaCode";
    public const string MissingPackingHouseCode = "MissingPackingHouseCode";
    public const string MissingHarvestDate = "MissingHarvestDate";
    public const string GardenCertificationExpired = "GardenCertificationExpired";
    public const string LabTestFailed = "LabTestFailed";
    public const string MissingLabTestCadmium = "MissingLabTestCadmium";
    public const string MissingLabTestAuramineO = "MissingLabTestAuramineO";
}
