namespace Arily.Enums;

/// <summary>Trạng thái bảng kê thu mua (Mẫu số 02/TNDN, TT 20/2026/TT-BTC).</summary>
public enum PurchaseStatementStatus
{
    /// <summary>Nháp: sửa kỳ/địa điểm, tạo lại dòng hoặc xoá được. Một đơn mua có thể nằm trong nhiều bản nháp.</summary>
    Draft = 0,

    /// <summary>Đã khoá: không sửa, không xoá. Mỗi đơn mua chỉ thuộc tối đa một bảng kê đã khoá.</summary>
    Locked = 1
}
