using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>The person create and edit form (TASK-080): every field, pre-filled when editing.</summary>
public static class PersonForm
{
    public const string FirstName = "firstName";
    public const string LastName = "lastName";
    public const string Email = "email";
    public const string CellPhone = "cellPhone";
    public const string HomePhone = "homePhone";
    public const string Company = "company";
    public const string Division = "division";
    public const string Role = "role";
    public const string Relationship = "relationship";
    public const string Active = "active";
    public const string InactiveDate = "inactiveDate";

    public static FieldEditOptions Options(string title, Person? person) => new(title,
    [
        new FieldEditField(FirstName, "First name", person?.FirstName ?? "", Required: true),
        new FieldEditField(LastName, "Last name", person?.LastName ?? ""),
        new FieldEditField(Email, "Email", person?.EmailAddress ?? ""),
        new FieldEditField(CellPhone, "Cell phone", person?.CellPhone ?? ""),
        new FieldEditField(HomePhone, "Home phone", person?.HomePhone ?? ""),
        new FieldEditField(Company, "Company", person?.Company ?? ""),
        new FieldEditField(Division, "Division", person?.Division ?? ""),
        new FieldEditField(Role, "Role", person?.Role ?? ""),
        new FieldEditField(Relationship, "Relationship", person?.Relationship ?? ""),
        new FieldEditField(Active, "Active (Yes/No)", person is null || person.Active ? "Yes" : "No"),
        new FieldEditField(InactiveDate, "Inactive date (yyyy-MM-dd)", SituationDates.Day(person?.InactiveDate)),
    ]);

    /// <summary>Copies the form values onto <paramref name="person"/>; returns an error message, or null when valid.</summary>
    public static string? Apply(IReadOnlyDictionary<string, string> values, Person person)
    {
        string Value(string key) => values.TryGetValue(key, out string? value) ? value.Trim() : "";
        string? Optional(string key) => Value(key) is { Length: > 0 } value ? value : null;

        if (Value(FirstName).Length == 0)
        {
            return "First name is required.";
        }

        bool? active = Value(Active).ToLowerInvariant() switch
        {
            "" or "yes" or "y" or "true" => true,
            "no" or "n" or "false" => false,
            _ => null,
        };
        if (active is null)
        {
            return "Active must be Yes or No.";
        }

        if (!SituationDates.TryRead(Value(InactiveDate), out DateTime? inactive))
        {
            return "Inactive date must be a date such as 2026-03-04.";
        }

        person.FirstName = Value(FirstName);
        person.LastName = Value(LastName);
        person.EmailAddress = Optional(Email);
        person.CellPhone = Optional(CellPhone);
        person.HomePhone = Optional(HomePhone);
        person.Company = Optional(Company);
        person.Division = Optional(Division);
        person.Role = Optional(Role);
        person.Relationship = Optional(Relationship);
        person.Active = active.Value;
        person.InactiveDate = inactive;
        return null;
    }
}
