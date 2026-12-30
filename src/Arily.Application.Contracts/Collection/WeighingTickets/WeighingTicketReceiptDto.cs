namespace Arily.Collection.WeighingTickets;

/// <summary>Nội dung in phiếu cân cho máy in nhiệt Bluetooth.</summary>
public class WeighingTicketReceiptDto
{
    /// <summary>Các dòng text đã căn theo bề rộng khổ giấy (để xem trước).</summary>
    public string[] Lines { get; set; } = System.Array.Empty<string>();

    /// <summary>Chuỗi bytes ESC/POS mã hoá base64, app chỉ việc đẩy qua Bluetooth.</summary>
    public string EscPosBase64 { get; set; } = null!;
}
