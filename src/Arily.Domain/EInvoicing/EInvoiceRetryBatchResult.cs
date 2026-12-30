namespace Arily.EInvoicing;

/// <summary>Kết quả một lượt thử lại hoá đơn của một tenant.</summary>
public class EInvoiceRetryBatchResult
{
    public int Processed { get; set; }
    public int Issued { get; set; }

    /// <summary>Provider vẫn lỗi hoặc có lỗi khác.</summary>
    public int Failed { get; set; }

    /// <summary>Bỏ qua vì xung đột đồng thời.</summary>
    public int Skipped { get; set; }
}
