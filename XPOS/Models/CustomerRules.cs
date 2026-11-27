using System.Net.Mail;

namespace Xpos.UI.Models;

public static class CustomerRules
{
    public static string NormalizePhone(string value)
    {
        var raw = value.Trim();
        if (raw.Length == 0) return "";
        if (raw.Any(c => !char.IsAsciiDigit(c) && c is not ('+' or ' ' or '-' or '(' or ')')) ||
            raw.Count(c => c == '+') > 1 || (raw.Contains('+') && !raw.StartsWith('+')))
            throw new ArgumentException("Enter a valid phone number, for example 077 123 4567 or +94 77 123 4567.");
        var digits = CustomerStore.Digits(raw);
        if (raw.StartsWith("00")) digits = digits[2..];
        else if (!raw.StartsWith('+'))
        {
            if (digits.Length == 10 && digits.StartsWith('0')) digits = "94" + digits[1..];
            else if (digits.Length == 9) digits = "94" + digits;
        }
        if (digits.Length == 12 && digits.StartsWith("940")) digits = "94" + digits[3..];
        if (digits.Length is < 7 or > 15 || digits.StartsWith('0'))
            throw new ArgumentException("Enter a valid local or international phone number.");
        return "+" + digits;
    }

    public static bool SamePhone(string a, string b)
    {
        string Key(string value) { try { return NormalizePhone(value); } catch (ArgumentException) { return CustomerStore.Digits(value); } }
        var key = Key(a);
        return key.Length > 0 && key == Key(b);
    }

    public static bool MatchesPhone(string phone, string query)
    {
        var digits = CustomerStore.Digits(query);
        if (digits.Length == 0) return false;
        var stored = CustomerStore.Digits(phone);
        if (stored.Contains(digits, StringComparison.Ordinal)) return true;
        if (stored.StartsWith("94") && digits.StartsWith('0') && stored[2..].Contains(digits[1..], StringComparison.Ordinal)) return true;
        try { return stored.Contains(CustomerStore.Digits(NormalizePhone(query)), StringComparison.Ordinal); }
        catch (ArgumentException) { return false; }
    }

    public static Dictionary<string,string> Validate(Customer customer)
    {
        var errors = new Dictionary<string,string>();
        if (string.IsNullOrWhiteSpace(customer.Name) || customer.Name.Trim().Length > 150) errors["name"] = "Enter a customer name of up to 150 characters.";
        if (customer.Id == Guid.Empty) errors["name"] = "Invalid customer identifier.";
        if (customer.Notes.Length > 2000) errors["notes"] = "Notes cannot exceed 2,000 characters.";
        if (customer.Address.Length > 500) errors["address"] = "Address cannot exceed 500 characters.";
        if (customer.Groups.Length > 20 || customer.Groups.Any(g => string.IsNullOrWhiteSpace(g) || g.Trim().Length > 50 || g.Contains(','))) errors["groups"] = "Use up to 20 group names, each up to 50 characters.";
        try { NormalizePhone(customer.Phone); } catch (ArgumentException e) { errors["phone"] = e.Message; }
        var email = customer.Email.Trim();
        if (email.Length > 254 || email.Length > 0 && (!MailAddress.TryCreate(email, out var parsed) ||
            !string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase))) errors["email"] = "Enter a valid email address.";
        return errors;
    }

    public static string CsvCell(string value)
    {
        if (value.SkipWhile(c => char.IsWhiteSpace(c) || c == '\ufeff').FirstOrDefault() is '=' or '+' or '-' or '@' || value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
