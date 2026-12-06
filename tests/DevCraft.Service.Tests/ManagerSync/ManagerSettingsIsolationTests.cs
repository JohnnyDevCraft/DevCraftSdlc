using System.Reflection;
using DevCraft.Core.Configuration;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-054 (R8, TASK-056): a general settings save, from any client, never clears Manager settings.</summary>
[Collection("Service")]
public class ManagerSettingsIsolationTests
{
    [Fact]
    public async Task GeneralSettingsSaveKeepsManagerSettings()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        (await ManagerSettingsApiTests.Put(client, """{"useDefaultOrigin":false,"customOrigin":"https://manager.example.com","intervalSeconds":120,"directivesEnabled":true,"clientIdOverride":"manual-client","installationName":"Isolated"}""")).EnsureSuccessStatusCode();
        var before = await client.GetStringAsync("/api/manager/settings");
        var stale = await client.GetStringAsync("/api/settings");

        (await client.PutAsync("/api/settings", Json(stale))).EnsureSuccessStatusCode();
        Assert.Equal(before, await client.GetStringAsync("/api/manager/settings"));

        (await client.PutAsync("/api/settings", Json("{}"))).EnsureSuccessStatusCode();
        Assert.Equal(before, await client.GetStringAsync("/api/manager/settings"));

        Assert.DoesNotContain("manager", await client.GetStringAsync("/api/settings"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("manager", File.ReadAllText(Path.Combine(factory.Root, "AppConfig.json")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AppConfigHasNoManagerSection()
    {
        var names = PropertyNames(typeof(AppConfig), []).ToList();

        Assert.NotEmpty(names);
        Assert.DoesNotContain(names, name => name.Contains("Manager", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> PropertyNames(Type type, HashSet<Type> seen)
    {
        if (!seen.Add(type))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            yield return $"{type.Name}.{property.Name}";
            var propertyType = property.PropertyType;
            if (propertyType.Namespace == typeof(AppConfig).Namespace && propertyType.IsClass)
            {
                foreach (var nested in PropertyNames(propertyType, seen))
                {
                    yield return nested;
                }
            }
        }
    }

    private static StringContent Json(string body) => new(body, System.Text.Encoding.UTF8, "application/json");
}
