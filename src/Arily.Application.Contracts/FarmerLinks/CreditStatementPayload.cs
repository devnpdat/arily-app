using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Arily.FarmerLinks;

/// <summary>
/// P3-07: dữ liệu chuẩn hoá để băm (SHA-256) và ký (HMAC). Thứ tự trường cố định, số theo InvariantCulture, tiền đã làm tròn VND.
/// Không có SĐT, toạ độ, CCCD.
/// </summary>
public static class CreditStatementPayload
{
    public static string Build(CreditStatementModel m)
    {
        var data = new PayloadDto
        {
            Ref = m.ReferenceNo,
            Tenant = m.TenantName,
            Farmer = m.FarmerId.ToString("D"),
            From = m.PeriodFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            To = m.PeriodTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IssuedAt = m.IssuedAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            Rows = m.Rows.Select(r => new RowDto
            {
                Month = r.Year.ToString("0000", CultureInfo.InvariantCulture) + "-" + r.Month.ToString("00", CultureInfo.InvariantCulture),
                Tickets = r.TicketCount,
                Kg = r.PayableKg.ToString("0.###", CultureInfo.InvariantCulture),
                Goods = VndMoney.Round(r.GoodsAmount).ToString("0", CultureInfo.InvariantCulture),
                Paid = VndMoney.Round(r.PaidAmount).ToString("0", CultureInfo.InvariantCulture),
                End = VndMoney.Round(r.EndBalance).ToString("0", CultureInfo.InvariantCulture)
            }).ToList(),
            TotalTickets = m.TotalTicketCount,
            TotalKg = m.TotalPayableKg.ToString("0.###", CultureInfo.InvariantCulture),
            TotalGoods = VndMoney.Round(m.TotalGoodsAmount).ToString("0", CultureInfo.InvariantCulture),
            TotalPaid = VndMoney.Round(m.TotalPaidAmount).ToString("0", CultureInfo.InvariantCulture),
            Ending = VndMoney.Round(m.EndingBalance).ToString("0", CultureInfo.InvariantCulture)
        };
        return JsonSerializer.Serialize(data);
    }

    private sealed class PayloadDto
    {
        public string Ref { get; set; } = "";
        public string Tenant { get; set; } = "";
        public string Farmer { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string IssuedAt { get; set; } = "";
        public List<RowDto> Rows { get; set; } = new();
        public int TotalTickets { get; set; }
        public string TotalKg { get; set; } = "";
        public string TotalGoods { get; set; } = "";
        public string TotalPaid { get; set; } = "";
        public string Ending { get; set; } = "";
    }

    private sealed class RowDto
    {
        public string Month { get; set; } = "";
        public int Tickets { get; set; }
        public string Kg { get; set; } = "";
        public string Goods { get; set; } = "";
        public string Paid { get; set; } = "";
        public string End { get; set; } = "";
    }
}
