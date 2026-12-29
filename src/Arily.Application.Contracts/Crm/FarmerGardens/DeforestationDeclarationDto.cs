using System;
using Arily.Enums;

namespace Arily.Crm.FarmerGardens;

/// <summary>
/// Đặt hoặc xoá tự khai "không chuyển đổi rừng sau 31/12/2020" của vườn (P3-03).
/// Clear = true: xoá khai báo (bỏ qua các trường còn lại). Paper/Verbal bắt buộc có EvidenceRef (tối đa 200).
/// </summary>
public class SetDeforestationDeclarationDto
{
    public bool Clear { get; set; }
    public DeforestationDeclarationSource? Source { get; set; }
    public string? EvidenceRef { get; set; }

    /// <summary>Thời điểm vườn tự khai (UTC). null = bây giờ.</summary>
    public DateTime? DeclaredAt { get; set; }
}
