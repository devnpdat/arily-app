using Volo.Abp.Settings;

namespace Arily.Settings;

public class ArilySettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(new SettingDefinition(
            ArilySettings.DisputeSlaHours,
            ArilySettings.DefaultDisputeSlaHours.ToString(),
            isVisibleToClients: false));

        foreach (var name in new[]
                 {
                     ArilySettings.EInvoiceSellerName,
                     ArilySettings.EInvoiceSellerTaxCode,
                     ArilySettings.EInvoiceSellerAddress,
                     ArilySettings.EInvoiceSellerPhone,
                     ArilySettings.EInvoiceSellerEmail,
                     ArilySettings.EInvoiceSellerBankAccount
                 })
        {
            context.Add(new SettingDefinition(name, defaultValue: null, isVisibleToClients: false));
        }
    }
}
