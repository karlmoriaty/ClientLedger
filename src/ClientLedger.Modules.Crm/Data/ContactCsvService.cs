using System.IO;
using System.Text;
using ClientLedger.Modules.Crm.Domain;
using ClientLedger.Security;

namespace ClientLedger.Modules.Crm.Data;

public sealed record ContactCsvPreview(IReadOnlyList<Contact> Contacts, IReadOnlyList<string> Errors);

public sealed class ContactCsvService(
    ContactStore contactStore,
    CustomerStore customerStore,
    IPermissionService permissions)
{
    public async Task<int> ExportAsync(string path, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.CrmDataExport);

        var contacts = await contactStore.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        await ContactCsvFile.WriteAsync(path, contacts, cancellationToken).ConfigureAwait(false);
        return contacts.Count;
    }

    public async Task<ContactCsvPreview> ParseAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            var text = await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            var customers = await customerStore.ListAsync(new CustomerQuery(), cancellationToken).ConfigureAwait(false);
            return ContactCsvFile.Parse(text, customers);
        }
        catch (Exception ex)
        {
            return new ContactCsvPreview([], [$"读取联系人 CSV 失败：{ex.Message}"]);
        }
    }

    public Task<(int Created, int Updated)> ImportAsync(
        IReadOnlyList<Contact> contacts,
        CancellationToken cancellationToken = default) =>
        contactStore.ImportAsync(contacts, cancellationToken);
}