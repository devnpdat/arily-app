using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Documents;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

public class DocumentNumberConcurrencyTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly DocumentNumberGenerator _generator;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IUnitOfWorkManager _uowManager;

    public DocumentNumberConcurrencyTests()
    {
        _generator = GetRequiredService<DocumentNumberGenerator>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _uowManager = GetRequiredService<IUnitOfWorkManager>();
    }

    private async Task<bool> ExistsAsync(string code)
    {
        var query = await _farmerRepository.GetQueryableAsync();
        return query.Any(x => x.Code == code);
    }

    [Fact]
    public async Task Parallel_Creates_Should_Get_Distinct_Codes()
    {
        var codes = await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
        {
            using var uow = _uowManager.Begin(requiresNew: true);
            var code = await _generator.NextAsync("ND", ExistsAsync);
            await _farmerRepository.InsertAsync(new Farmer(Guid.NewGuid(), null, code, "Nông dân " + i, "09000000" + i.ToString("D2")), autoSave: true);
            await uow.CompleteAsync();
            return code;
        }));

        codes.Distinct().Count().ShouldBe(12);
        codes.ShouldAllBe(c => c.StartsWith("ND") && c.Length == 2 + 6 + 1 + 4);
    }

    [Fact]
    public async Task Sequential_Calls_Should_Skip_Used_Codes()
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < 5; i++)
        {
            var code = await _generator.NextAsync("KH", c => Task.FromResult(seen.Contains(c)));
            seen.Add(code).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Collision_Should_Retry_To_Next_Free_Number()
    {
        // Giả lập 3 số đầu đã bị người khác chiếm (kể cả khi dò chia đôi thấy trống): vẫn không trả mã đã dùng.
        string? first = null;
        var taken = new HashSet<string>();
        var code = await _generator.NextAsync("PM", c =>
        {
            first ??= c;
            return Task.FromResult(taken.Contains(c) || c.EndsWith("-0001") || c.EndsWith("-0002") || c.EndsWith("-0003"));
        });
        code.ShouldEndWith("-0004");
    }

    [Fact]
    public async Task Random_Suffix_Branch_Should_Have_4_Chars_And_Spread()
    {
        // Mọi mã không có hậu tố đều đã dùng: buộc đi vào nhánh hậu tố ngẫu nhiên.
        var codes = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var code = await _generator.NextAsync("RS", c => Task.FromResult(c.Split('-').Length == 2));
            var parts = code.Split('-');
            parts.Length.ShouldBe(3);
            parts[2].Length.ShouldBe(4);
            codes.Add(code);
        }

        codes.Count.ShouldBeGreaterThan(32);
    }
}
