using System.IO;
using System.Text;
using ClientLedger.Modules.Crm.Domain;
using ClientLedger.Security;

namespace ClientLedger.Modules.Crm.Data;

public sealed record CustomerCsvPreview(IReadOnlyList<Customer> Customers, IReadOnlyList<string> Errors);

public sealed class CustomerCsvService(
    CustomerStore customerStore,
    IPermissionService permissions,
    IUserContext userContext)
{
    public async Task<int> ExportAsync(string path, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.CrmDataExport);

        var customers = await customerStore.ListAsync(new CustomerQuery(), cancellationToken).ConfigureAwait(false);
        await CustomerCsvFile.WriteAsync(path, customers, cancellationToken).ConfigureAwait(false);
        return customers.Count;
    }

    public async Task<CustomerCsvPreview> ParseAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            var text = await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            var forcedOwner = userContext.Current.Scope == DataScope.Owned ? userContext.Current.Actor : null;
            return CustomerCsvFile.Parse(text, forcedOwner);
        }
        catch (Exception ex)
        {
            return new CustomerCsvPreview([], [$"读取 CSV 失败：{ex.Message}"]);
        }
    }

    public Task<(int Created, int Updated)> ImportAsync(
        IReadOnlyList<Customer> customers,
        CancellationToken cancellationToken = default) =>
        customerStore.ImportAsync(customers, cancellationToken);
}