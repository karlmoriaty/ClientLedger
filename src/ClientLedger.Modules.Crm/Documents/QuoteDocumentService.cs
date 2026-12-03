using System.Printing;
using System.Windows.Controls;
using System.Windows.Documents;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Data;
using ClientLedger.Modules.Crm.Domain;
using ClientLedger.Security;
using ClientLedger.Shell.Services;

namespace ClientLedger.Modules.Crm.Documents;

public sealed class QuoteDocumentService(
    QuoteDocumentBuilder builder,
    CustomerStore customerStore,
    IPermissionService permissions,
    IAppLog log)
{
    public async Task PrintAsync(QuoteView view, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.CrmQuoteRead);

        var customer = await LoadCustomerAsync(view, cancellationToken).ConfigureAwait(true);
        var document = builder.Build(view, customer);
        var dialog = new PrintDialog();

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, $"报价单 {view.Quote.Number}");
        log.Info($"报价单已发送到打印机：{view.Quote.Number}");
    }

    public async Task ExportPdfAsync(QuoteView view, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.CrmQuoteRead);

        var customer = await LoadCustomerAsync(view, cancellationToken).ConfigureAwait(true);
        var document = builder.Build(view, customer);

        var queue = FindPdfQueue();
        var dialog = new PrintDialog
        {
            PrintQueue = queue
        };

        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, $"报价单 {view.Quote.Number}");
        log.Info($"报价单 PDF 已通过 Microsoft Print to PDF 输出：{view.Quote.Number}");
    }

    private async Task<Customer?> LoadCustomerAsync(QuoteView view, CancellationToken cancellationToken)
    {
        try
        {
            return await customerStore.GetAsync(view.Quote.CustomerId, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            log.Warn($"读取报价客户信息失败，继续使用报价上的客户名称：{view.Quote.Number}", ex);
            return null;
        }
    }

    private static PrintQueue FindPdfQueue()
    {
        try
        {
            var server = new LocalPrintServer();
            var queue = server
                .GetPrintQueues()
                .FirstOrDefault(item =>
                    item.Name.Contains("Microsoft Print to PDF", StringComparison.OrdinalIgnoreCase)
                    || item.Name.Contains("Print to PDF", StringComparison.OrdinalIgnoreCase));

            return queue ?? throw new InvalidOperationException(
                "未找到 Microsoft Print to PDF 虚拟打印机。请先在 Windows 设置中启用该打印机，或使用普通打印对话框选择 PDF 打印机。");
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException(
                "无法访问 Windows 打印服务。请确认 Print Spooler 服务已启动，并已安装 Microsoft Print to PDF。",
                ex);
        }
    }
}