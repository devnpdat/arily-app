namespace Arily.Inventory;

/// <summary>
/// Mã vấn đề khi kiểm tra sẵn sàng EUDR của lô (tính lúc đọc, không lưu).
/// Căn cứ: Quy định (EU) 2023/1115, sửa bởi 2025/2650. Đối chiếu văn bản gốc trước khi dùng chính thức.
/// </summary>
public static class EudrIssueCodes
{
    // Blocker
    public const string NoGarden = "NoGarden";
    public const string GardenNoLocation = "GardenNoLocation";
    public const string GardenPolygonRequired = "GardenPolygonRequired";
    public const string MissingHarvestDate = "MissingHarvestDate";
    public const string MissingQuantity = "MissingQuantity";

    // Warning
    public const string PointLowPrecision = "PointLowPrecision";
    public const string NoDeforestationDeclaration = "NoDeforestationDeclaration";
    public const string UnknownArea = "UnknownArea";
    public const string MissingHsCode = "MissingHsCode";
}
