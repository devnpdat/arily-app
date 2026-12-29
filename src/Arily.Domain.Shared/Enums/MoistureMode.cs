namespace Arily.Enums;

/// <summary>Cách tính khối lượng trừ độ ẩm.</summary>
public enum MoistureMode
{
    /// <summary>Theo công thức quy đổi về độ ẩm chuẩn.</summary>
    Formula = 1,

    /// <summary>Theo bảng bậc (chưa hỗ trợ, chọn sẽ bị từ chối).</summary>
    Table = 2
}
