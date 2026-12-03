using System.Threading;
using System.Windows.Documents;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Documents;
using ClientLedger.Modules.Crm.Domain;

namespace ClientLedger.Tests;

public sealed class QuoteDocumentTests
{
    [Fact]
    public void Build_ContainsQuoteHeaderLinesAndTotals()
    {
        string? text = null;
        Exception? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                var clock = new FixedClock(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
                var builder = new QuoteDocumentBuilder(AppInfo.Current, clock);
                var quote = new Quote
                {
                    Id = "q1",
                    Number = "Q202612-001",
                    CustomerId = "cus1",
                    CustomerName = "客户甲",
                    Title = "年度服务报价",
                    Status = QuoteStatus.Sent,
                    DiscountPercent = 10m,
                    TaxPercent = 13m,
                    ValidUntil = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)
                };
                var line = new QuoteLine
                {
                    Id = "ql1",
                    QuoteId = "q1",
                    Name = "咨询服务",
                    Spec = "Q4",
                    Unit = "次",
                    Quantity = 2m,
                    UnitPrice = 1000m,
                    DiscountPercent = 5m
                };
                var view = new QuoteView(quote, [line], QuoteCalculator.Calculate([line], quote.DiscountPercent, quote.TaxPercent));
                var customer = new Customer
                {
                    Id = "cus1",
                    Name = "客户甲",
                    Phone = "13800000000",
                    Email = "customer@example.com",
                    Address = "上海市"
                };

                var profile = new CompanyProfile
                {
                    CompanyName = "测试公司",
                    Phone = "021-12345678",
                    Address = "上海市",
                    FooterNote = "测试页脚"
                };
                var document = builder.Build(view, customer, profile);
                text = new TextRange(document.ContentStart, document.ContentEnd).Text;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.NotNull(text);
        Assert.Contains("报价单", text);
        Assert.Contains("Q202612-001", text);
        Assert.Contains("客户甲", text);
        Assert.Contains("咨询服务", text);
        Assert.Contains("测试公司", text);
        Assert.Contains("测试页脚", text);
        Assert.Contains("含税合计", text);
        Assert.Contains("1,932.30", text);
    }
}