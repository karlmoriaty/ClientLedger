using System.IO;
using System.Text;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Domain;

namespace ClientLedger.Modules.Crm.Data;

internal static class ContactCsvFile
{
    private static readonly string[] Headers =
    [
        "联系人ID",
        "客户ID",
        "客户名称",
        "姓名",
        "职务",
        "电话",
        "邮箱",
        "微信",
        "主联系人",
        "备注"
    ];

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["联系人ID"] = "id",
        ["联系人编号"] = "id",
        ["ID"] = "id",
        ["contactId"] = "id",
        ["contact_id"] = "id",
        ["客户ID"] = "customerId",
        ["CustomerID"] = "customerId",
        ["customer_id"] = "customerId",
        ["客户名称"] = "customerName",
        ["customerName"] = "customerName",
        ["customer_name"] = "customerName",
        ["姓名"] = "name",
        ["name"] = "name",
        ["职务"] = "title",
        ["职位"] = "title",
        ["title"] = "title",
        ["电话"] = "phone",
        ["phone"] = "phone",
        ["邮箱"] = "email",
        ["email"] = "email",
        ["微信"] = "wechat",
        ["weixin"] = "wechat",
        ["wechat"] = "wechat",
        ["主联系人"] = "primary",
        ["primary"] = "primary",
        ["是主联系人"] = "primary",
        ["备注"] = "note",
        ["note"] = "note"
    };

    public static async Task WriteAsync(
        string path,
        IReadOnlyList<Contact> contacts,
        CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        await writer.WriteLineAsync(string.Join(",", Headers.Select(Escape))).ConfigureAwait(false);

        foreach (var contact in contacts)
        {
            var values = new[]
            {
                contact.Id,
                contact.CustomerId,
                contact.CustomerName,
                contact.Name,
                contact.Title,
                contact.Phone,
                contact.Email,
                contact.WeChat,
                contact.IsPrimary ? "是" : "否",
                contact.Note
            };

            await writer.WriteLineAsync(string.Join(",", values.Select(Escape))).ConfigureAwait(false);
        }
    }

    public static ContactCsvPreview Parse(string text, IReadOnlyList<Customer> customers)
    {
        var rows = ParseRows(text);
        if (rows.Count == 0)
        {
            return new ContactCsvPreview([], ["CSV 文件为空。"]);
        }

        var fieldMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < rows[0].Count; index++)
        {
            var header = rows[0][index].Trim().TrimStart('\uFEFF');
            if (Aliases.TryGetValue(header, out var key) && !fieldMap.ContainsKey(key))
            {
                fieldMap[key] = index;
            }
        }

        if (!fieldMap.ContainsKey("name"))
        {
            return new ContactCsvPreview([], ["CSV 文件缺少“姓名”列。"]);
        }

        if (!fieldMap.ContainsKey("customerId") && !fieldMap.ContainsKey("customerName"))
        {
            return new ContactCsvPreview([], ["CSV 文件缺少“客户ID”或“客户名称”列。"]);
        }

        var customersById = customers.ToDictionary(customer => customer.Id, StringComparer.OrdinalIgnoreCase);
        var customersByName = customers
            .GroupBy(customer => customer.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        var contacts = new List<Contact>();
        var errors = new List<string>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 1; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var rowNumber = index + 1;
            var name = Get(row, fieldMap, "name")?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"第 {rowNumber} 行：联系人姓名不能为空。");
                continue;
            }

            var customerId = Get(row, fieldMap, "customerId")?.Trim() ?? string.Empty;
            var customerName = Get(row, fieldMap, "customerName")?.Trim() ?? string.Empty;
            Customer? customer = null;

            if (customerId.Length > 0)
            {
                customersById.TryGetValue(customerId, out customer);
                if (customer is null)
                {
                    errors.Add($"第 {rowNumber} 行：客户ID不存在或不可见（{customerId}）。");
                    continue;
                }
            }
            else if (customerName.Length > 0)
            {
                if (!customersByName.TryGetValue(customerName, out var matches))
                {
                    errors.Add($"第 {rowNumber} 行：客户名称不存在或不可见（{customerName}）。");
                    continue;
                }

                if (matches.Count > 1)
                {
                    errors.Add(
                        $"第 {rowNumber} 行：客户名称对应多个客户，请填写客户ID（{customerName}）。");
                    continue;
                }

                customer = matches[0];
            }
            else
            {
                errors.Add($"第 {rowNumber} 行：必须填写客户ID或客户名称。");
                continue;
            }

            var contactId = Get(row, fieldMap, "id")?.Trim() ?? string.Empty;
            if (contactId.Length == 0)
            {
                contactId = Ids.New("ct");
            }
            else if (!seenIds.Add(contactId))
            {
                errors.Add($"第 {rowNumber} 行：联系人ID重复（{contactId}）。");
                continue;
            }

            var primaryText = Get(row, fieldMap, "primary")?.Trim();
            var primary = ParseBool(primaryText);
            if (primaryText is { Length: > 0 } && primary is null)
            {
                errors.Add($"第 {rowNumber} 行：无法识别主联系人字段“{primaryText}”。");
                continue;
            }

            contacts.Add(new Contact
            {
                Id = contactId,
                CustomerId = customer.Id,
                CustomerName = customer.Name,
                Name = name,
                Title = Get(row, fieldMap, "title")?.Trim() ?? string.Empty,
                Phone = Get(row, fieldMap, "phone")?.Trim() ?? string.Empty,
                Email = Get(row, fieldMap, "email")?.Trim() ?? string.Empty,
                WeChat = Get(row, fieldMap, "wechat")?.Trim() ?? string.Empty,
                IsPrimary = primary ?? false,
                Note = Get(row, fieldMap, "note")?.Trim() ?? string.Empty
            });
        }

        return new ContactCsvPreview(contacts, errors);
    }

    private static string? Get(IReadOnlyList<string> row, IReadOnlyDictionary<string, int> fieldMap, string key)
    {
        if (!fieldMap.TryGetValue(key, out var index) || index >= row.Count)
        {
            return null;
        }

        var value = row[index];
        if (value.Length >= 2 && value[0] == '\'' && "=+-@".Contains(value[1]))
        {
            return value[1..];
        }

        return value;
    }

    private static bool? ParseBool(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "是" or "true" or "1" or "yes" or "y" => true,
            "否" or "false" or "0" or "no" or "n" => false,
            _ => null
        };
    }

    private static string Escape(string? value)
    {
        value ??= string.Empty;

        if (value.Length > 0 && "=+-@".Contains(value[0]))
        {
            value = "'" + value;
        }

        if (value.Contains('"') || value.Contains(',') || value.Contains('\r') || value.Contains('\n'))
        {
            return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return value;
    }

    private static List<List<string>> ParseRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];

            if (index == 0 && character == '\uFEFF')
            {
                continue;
            }

            if (inQuotes)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            switch (character)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    row.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                case '\n':
                    if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                    {
                        index++;
                    }

                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = [];
                    break;
                default:
                    field.Append(character);
                    break;
            }
        }

        if (inQuotes)
        {
            throw new InvalidDataException("CSV 引号未闭合。");
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}