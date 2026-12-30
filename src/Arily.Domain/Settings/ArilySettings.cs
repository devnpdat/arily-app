namespace Arily.Settings;

public static class ArilySettings
{
    private const string Prefix = "Arily";

    /// <summary>Số giờ (giờ thường) tối đa để xử lý khiếu nại, theo tenant. Mặc định 48.</summary>
    public const string DisputeSlaHours = Prefix + ".Disputes.SlaHours";

    public const int DefaultDisputeSlaHours = 48;

    // Thông tin người bán trên hoá đơn điện tử, theo tenant (P2-04b). Chưa đặt thì dùng cấu hình App:EInvoice:Seller:*.
    public const string EInvoiceSellerName = Prefix + ".EInvoice.Seller.Name";
    public const string EInvoiceSellerTaxCode = Prefix + ".EInvoice.Seller.TaxCode";
    public const string EInvoiceSellerAddress = Prefix + ".EInvoice.Seller.Address";
    public const string EInvoiceSellerPhone = Prefix + ".EInvoice.Seller.Phone";
    public const string EInvoiceSellerEmail = Prefix + ".EInvoice.Seller.Email";
    public const string EInvoiceSellerBankAccount = Prefix + ".EInvoice.Seller.BankAccount";
}
