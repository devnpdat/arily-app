using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Arily.Localization;
using Arily.Plans;
using Volo.Abp.Application.Services;

namespace Arily;

/* Inherit your application services from this class.
 */
public abstract class ArilyAppService : ApplicationService
{
    protected ArilyAppService()
    {
        LocalizationResource = typeof(ArilyResource);
    }

    /// <summary>Chặn xuất file khi gói của tenant tắt feature Arily.ExcelExport (W-15). Host được miễn.</summary>
    protected Task EnsureCanExportAsync() =>
        LazyServiceProvider.LazyGetRequiredService<PlanLimitChecker>().EnsureCanExportAsync();
}
