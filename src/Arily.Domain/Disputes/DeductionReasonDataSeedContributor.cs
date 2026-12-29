using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Guids;
using Volo.Abp.Linq;

namespace Arily.Disputes;

/// <summary>Seed danh mục lý do trừ mặc định theo tenant. Idempotent theo Code (đã có thì bỏ qua).</summary>
public class DeductionReasonDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    public static readonly IReadOnlyList<(string Code, DeductionType Type, string Name, string? Template, int Order)> Defaults =
        new List<(string, DeductionType, string, string?, int)>
        {
            ("TARE_BAG", DeductionType.Tare, "Trừ bì/bao", "Trừ bì bao đựng", 1),
            ("MOISTURE", DeductionType.Moisture, "Độ ẩm", "Trừ do độ ẩm cao hơn mức quy định", 2),
            ("IMPURITY", DeductionType.Impurity, "Tạp chất", "Trừ do lẫn tạp chất", 3),
            ("QUALITY", DeductionType.Loss, "Chất lượng/loại", "Trừ do chất lượng không đạt loại thu mua", 4),
            ("OTHER", DeductionType.Other, "Khác", null, 99),
        };

    private readonly IRepository<DeductionReason, Guid> _repository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICurrentTenant _currentTenant;
    private readonly IAsyncQueryableExecuter _asyncExecuter;

    public DeductionReasonDataSeedContributor(
        IRepository<DeductionReason, Guid> repository,
        IGuidGenerator guidGenerator,
        ICurrentTenant currentTenant,
        IAsyncQueryableExecuter asyncExecuter)
    {
        _asyncExecuter = asyncExecuter;
        _repository = repository;
        _guidGenerator = guidGenerator;
        _currentTenant = currentTenant;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        using (_currentTenant.Change(context.TenantId))
        {
            var query = await _repository.GetQueryableAsync();
            var existingCodes = (await _asyncExecuter.ToListAsync(query.Select(x => x.Code))).ToHashSet();

            foreach (var d in Defaults.Where(x => !existingCodes.Contains(x.Code)))
            {
                await _repository.InsertAsync(
                    new DeductionReason(_guidGenerator.Create(), context.TenantId, d.Code, d.Type, d.Name, d.Template, d.Order),
                    autoSave: true);
            }
        }
    }

}
