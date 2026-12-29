namespace Arily.Settings;

public static class ArilySettings
{
    private const string Prefix = "Arily";

    /// <summary>Số giờ (giờ thường) tối đa để xử lý khiếu nại, theo tenant. Mặc định 48.</summary>
    public const string DisputeSlaHours = Prefix + ".Disputes.SlaHours";

    public const int DefaultDisputeSlaHours = 48;
}
