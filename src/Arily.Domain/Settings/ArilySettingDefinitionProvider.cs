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
    }
}
