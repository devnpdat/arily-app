using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Arily.EInvoicing;

/// <summary>
/// Provider giả: không gọi mạng, nhớ các IdempotencyKey đã phát hành và trả lại đúng hoá đơn cũ khi nhận khoá trùng.
/// Chỉ được dùng khi App:EInvoice:Provider = "Fake" hoặc môi trường Development/Test (xem <see cref="EInvoiceProviderResolver"/>).
/// Có sẵn công tắc lỗi và danh sách request đã nhận để test điều khiển.
/// </summary>
[ExposeServices(typeof(IEInvoiceProvider), typeof(FakeEInvoiceProvider))]
public class FakeEInvoiceProvider : IEInvoiceProvider, ISingletonDependency
{
    public const string ProviderName = "Fake";

    private readonly object _gate = new();
    private readonly List<EInvoiceIssueRequest> _issueRequests = new();
    private readonly List<EInvoiceCancelRequest> _cancelRequests = new();
    private readonly Dictionary<string, EInvoiceIssueResult> _issued = new();
    private int _nextNumber;
    private int _failNext;
    private bool _failCancel;

    public string Name => ProviderName;

    /// <summary>Request phát hành đã nhận, theo thứ tự (kể cả lần bị cho lỗi).</summary>
    public IReadOnlyList<EInvoiceIssueRequest> IssueRequests
    {
        get { lock (_gate) return _issueRequests.ToList(); }
    }

    public IReadOnlyList<EInvoiceCancelRequest> CancelRequests
    {
        get { lock (_gate) return _cancelRequests.ToList(); }
    }

    /// <summary>Cho <paramref name="count"/> lần IssueAsync kế tiếp trả lỗi.</summary>
    public void FailNext(int count)
    {
        lock (_gate) _failNext = count;
    }

    public void FailCancel(bool fail)
    {
        lock (_gate) _failCancel = fail;
    }

    public void Reset()
    {
        lock (_gate)
        {
            _issueRequests.Clear();
            _cancelRequests.Clear();
            _issued.Clear();
            _nextNumber = 0;
            _failNext = 0;
            _failCancel = false;
        }
    }

    public Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _issueRequests.Add(request);

            // Giống provider thật: khoá đã phát hành thì trả lại đúng hoá đơn cũ, không tạo hoá đơn mới.
            if (_issued.TryGetValue(request.IdempotencyKey, out var previous))
                return Task.FromResult(previous);

            if (_failNext > 0)
            {
                _failNext--;
                return Task.FromResult(EInvoiceIssueResult.Fail("FAKE_ERROR", "Fake provider failure"));
            }

            _nextNumber++;
            var result = EInvoiceIssueResult.Ok(
                "FAKE-" + _nextNumber.ToString("D7"),
                "C26FAK",
                _nextNumber.ToString("D7"),
                DateTime.UtcNow,
                "LOOKUP" + _nextNumber.ToString("D7"));
            _issued[request.IdempotencyKey] = result;
            return Task.FromResult(result);
        }
    }

    /// <summary>Số hoá đơn Fake đã phát hành thật (khoá trùng chỉ tính một).</summary>
    public int IssuedCount
    {
        get { lock (_gate) return _issued.Count; }
    }

    public Task CancelAsync(EInvoiceCancelRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _cancelRequests.Add(request);
            if (_failCancel)
                throw new InvalidOperationException("Fake provider cancel failure");
        }

        return Task.CompletedTask;
    }
}
