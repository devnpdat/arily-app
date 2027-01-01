using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.Validation.StringValues;

namespace Arily.Plans;

/// <summary>
/// Định nghĩa feature của gói cước. Giá trị mặc định = gói Pro để tenant có sẵn (chưa có FeatureValues) không bị siết.
/// Tenant đăng ký mới được ghi giá trị gói Trial vào FeatureValues (provider "T").
/// </summary>
public class ArilyFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var d = ArilyPlans.Default;
        var group = context.AddGroup(ArilyFeatures.GroupName, new FixedLocalizableString("Arily"));

        group.AddFeature(
            ArilyFeatures.Plan,
            defaultValue: d.Name,
            displayName: new FixedLocalizableString("Gói cước"),
            valueType: new FreeTextStringValueType());

        group.AddFeature(
            ArilyFeatures.MaxUsers,
            defaultValue: d.MaxUsers.ToString(),
            displayName: new FixedLocalizableString("Số người dùng tối đa (-1 = không giới hạn)"),
            valueType: new FreeTextStringValueType(new NumericValueValidator(-1, 1_000_000)));

        group.AddFeature(
            ArilyFeatures.MaxPurchaseTicketsPerMonth,
            defaultValue: d.MaxPurchaseTicketsPerMonth.ToString(),
            displayName: new FixedLocalizableString("Số phiếu cân tối đa mỗi tháng (-1 = không giới hạn)"),
            valueType: new FreeTextStringValueType(new NumericValueValidator(-1, 100_000_000)));

        group.AddFeature(
            ArilyFeatures.MaxDevices,
            defaultValue: d.MaxDevices.ToString(),
            displayName: new FixedLocalizableString("Số thiết bị tối đa (-1 = không giới hạn)"),
            valueType: new FreeTextStringValueType(new NumericValueValidator(-1, 1_000_000)));

        group.AddFeature(
            ArilyFeatures.ExcelExport,
            defaultValue: d.ExcelExport ? "true" : "false",
            displayName: new FixedLocalizableString("Xuất Excel"),
            valueType: new ToggleStringValueType());
    }
}
