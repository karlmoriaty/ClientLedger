using System.IO;
using System.Text;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Domain;

namespace ClientLedger.Modules.Crm.Data;

internal static class CustomerCsvFile
{
    private static readonly string[] Headers =
    [
        "客户ID",
        "客户名称",
        "行业",
        "规模",
        "来源",
        "等级",
        "阶段",
        "负责人",
        "电话",
        "邮箱",
        "网站",
        "地址",
        "标签",
        "备注"
    ];

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["客户ID"] = "id",
        ["客户编号"] = "id",
        ["ID"] = "id",

        ["客户名称"] = "name",
        ["名称"] = "name",
        ["客户"] = "name",
        ["name"] = "name",
        ["行业"] = "industry",
        ["industry"] = "industry",
        ["规模"] = "scale",
        ["scale"] = "scale",
        ["来源"] = "source",
        ["source"] = "source",
        ["等级"] = "grade",
        ["grade"] = "grade",
        ["阶段"] = "status",
        ["状态"] = "status",
        ["status"] = "status",
        ["负责人"] = "owner",
        ["owner"] = "owner",
        ["电话"] = "phone",
        ["phone"] = "phone",
        ["邮箱"] = "email",
        ["email"] = "email",
        ["网站"] = "website",
        ["网址"] = "website",
        ["website"] = "website",
        ["地址"] = "address",
        ["address"] = "address",
        ["标签"] = "tags",
        ["tags"] = "tags",
        ["备注"] = "note",
        ["note"] = "note"
    };

    public static async Task WriteAsync(string path, IReadOnlyList<Customer> customers, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        await writer.WriteLineAsync(string.Join(",", Headers.Select(Escape))).ConfigureAwait(false);

        foreach (var customer in customers)
        {
            var values = new[]
            {
                customer.Id,
                customer.Name,
                customer.Industry,
                customer.Scale,
                customer.Source,
                CrmLabels.Text(customer.Grade),
                CrmLabels.Text(customer.Status),
                customer.Owner,
                customer.Phone,
                customer.Email,
                customer.Website,
                customer.Address,
                customer.Tags,
                customer.Note
            };

            await writer.WriteLineAsync(string.Join(",", values.Select(Escape))).ConfigureAwait(false);
        }
    }

    public static CustomerCsvPreview Parse(string text, string? forcedOwner)
    {
        var rows = ParseRows(text);
        if (rows.Count == 0)
        {
            return new CustomerCsvPreview([], ["CSV 文件为空。"]);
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
            return new CustomerCsvPreview([], ["CSV 文件缺少“客户名称”列。"]);
        }

        var customers = new List<Customer>();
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
                errors.Add($"第 {rowNumber} 行：客户名称不能为空。");
                continue;
            }

            var id = Get(row, fieldMap, "id")?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                id = Ids.New("cus");
            }
            else if (!seenIds.Add(id))
            {
                errors.Add($"第 {rowNumber} 行：客户ID重复（{id}）。");
                continue;
            }

            var gradeText = Get(row, fieldMap, "grade")?.Trim();
            var grade = ParseGrade(gradeText);
            if (gradeText is { Length: > 0 } && grade is null)
            {
                errors.Add($"第 {rowNumber} 行：无法识别等级“{gradeText}”。");
                continue;
            }

            var statusText = Get(row, fieldMap, "status")?.Trim();
            var status = ParseStatus(statusText);
            if (statusText is { Length: > 0 } && status is null)
            {
                errors.Add($"第 {rowNumber} 行：无法识别阶段“{statusText}”。");
                continue;
            }

            customers.Add(new Customer
            {
                Id = id,
                Name = name,
                Industry = Get(row, fieldMap, "industry")?.Trim() ?? string.Empty,
                Scale = Get(row, fieldMap, "scale")?.Trim() ?? string.Empty,
                Source = Get(row, fieldMap, "source")?.Trim() ?? string.Empty,
                Grade = grade ?? CustomerGrade.C,
                Status = status ?? CustomerStatus.Lead,
                Owner = forcedOwner ?? Get(row, fieldMap, "owner")?.Trim() ?? string.Empty,
                Phone = Get(row, fieldMap, "phone")?.Trim() ?? string.Empty,
                Email = Get(row, fieldMap, "email")?.Trim() ?? string.Empty,
                Website = Get(row, fieldMap, "website")?.Trim() ?? string.Empty,
                Address = Get(row, fieldMap, "address")?.Trim() ?? string.Empty,
                Tags = Get(row, fieldMap, "tags")?.Trim() ?? string.Empty,
                Note = Get(row, fieldMap, "note")?.Trim() ?? string.Empty
            });
        }

        return new CustomerCsvPreview(customers, errors);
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

    private static CustomerGrade? ParseGrade(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (Enum.TryParse<CustomerGrade>(value, true, out var parsed))
        {
            return parsed;
        }

        foreach (var grade in CrmLabels.Grades)
        {
            if (string.Equals(CrmLabels.Text(grade), value, StringComparison.OrdinalIgnoreCase))
            {
                return grade;
            }
        }

        return null;
    }

    private static CustomerStatus? ParseStatus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (Enum.TryParse<CustomerStatus>(value, true, out var parsed))
        {
            return parsed;
        }

        foreach (var status in CrmLabels.CustomerStatuses)
        {
            if (string.Equals(CrmLabels.Text(status), value, StringComparison.OrdinalIgnoreCase))
            {
                return status;
            }
        }

        return null;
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