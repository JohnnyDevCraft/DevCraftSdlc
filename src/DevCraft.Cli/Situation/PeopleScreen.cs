using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>Situational Awareness > Manage People (TASK-080): list, create, edit, delete and AI Assist.</summary>
public sealed class PeopleScreen(CliSession session)
{
    public const string Edit = "Edit";
    public const string Delete = "Delete";
    public const string Back = "Back";

    public void Run()
    {
        while (true)
        {
            var people = session.Call(ct => session.Client.GetPeopleAsync(ct));
            if (!people.IsSuccess)
            {
                session.Report(people);
                return;
            }

            List<Person> list = people.Value ?? [];
            NavigationResult result = session.Console.NavigateList(new NavigationListOptions("People",
                list.Select(p => new NavigationItem(p.Id.ToString(), Label(p))).ToList(),
                Hints: "Arrows move, Space or Enter opens, r refreshes, n new person, Esc back"));
            switch (result.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Create();
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(p => p.Id.ToString() == result.ItemId) is { } person:
                    Open(person);
                    break;
            }
        }
    }

    public static string Label(Person person)
    {
        string name = $"{person.FirstName} {person.LastName}".Trim();
        string[] details = [person.Role ?? "", person.Company ?? "", person.Relationship ?? "", person.Active ? "" : "inactive"];
        string extra = string.Join(", ", details.Where(d => d.Length > 0));
        return extra.Length == 0 ? name : $"{name} ({extra})";
    }

    private void Create()
    {
        FieldEditResult form = session.Console.EditFields(PersonForm.Options("New Person", null));
        if (!form.Saved)
        {
            return;
        }

        var person = new Person();
        if (PersonForm.Apply(form.Values, person) is { } error)
        {
            session.Console.WriteStatus(error + " Nothing was saved.");
            return;
        }

        session.Report(session.Call(ct => session.Client.CreatePersonAsync(person, ct)), $"Added {Label(person)}.");
    }

    private void Open(Person person)
    {
        while (true)
        {
            session.Console.WriteStatus(Details(person));
            string choice = session.Console.Select(Label(person), [Edit, Delete, AssistAction.Label, Back]);
            switch (choice)
            {
                case Edit:
                    person = EditPerson(person);
                    break;
                case Delete:
                    if (session.Confirm($"Delete {Label(person)}?"))
                    {
                        session.Report(session.Call(ct => session.Client.DeletePersonAsync(person.Id, ct)), "Deleted.");
                        return;
                    }

                    break;
                case AssistAction.Label:
                    new AssistAction(session).Run(AssistTargetType.Person, person.Id);
                    break;
                default:
                    return;
            }
        }
    }

    private Person EditPerson(Person person)
    {
        FieldEditResult form = session.Console.EditFields(PersonForm.Options($"Edit {Label(person)}", person));
        if (!form.Saved)
        {
            return person;
        }

        var edited = new Person { Id = person.Id };
        if (PersonForm.Apply(form.Values, edited) is { } error)
        {
            session.Console.WriteStatus(error + " Nothing was saved.");
            return person;
        }

        var result = session.Call(ct => session.Client.UpdatePersonAsync(edited, ct));
        session.Report(result, "Saved.");
        return result.IsSuccess ? result.Value ?? edited : person;
    }

    private static string Details(Person person) => string.Join(Environment.NewLine, new[]
    {
        $"Name: {person.FirstName} {person.LastName}".TrimEnd(),
        $"Email: {person.EmailAddress}",
        $"Cell phone: {person.CellPhone}",
        $"Home phone: {person.HomePhone}",
        $"Company: {person.Company}",
        $"Division: {person.Division}",
        $"Role: {person.Role}",
        $"Relationship: {person.Relationship}",
        $"Active: {(person.Active ? "Yes" : "No")}",
        $"Inactive date: {SituationDates.Day(person.InactiveDate)}",
    });
}
