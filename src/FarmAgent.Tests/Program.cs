using System.Reflection;
using FarmAgent.Tests;

var testTypes = Assembly.GetExecutingAssembly()
    .GetTypes()
    .Where(t => t.IsClass && !t.IsAbstract)
    .Where(t => t.GetMethods().Any(m => m.GetCustomAttribute<FactAttribute>() is not null))
    .OrderBy(t => t.Name);

var passed = 0;
var failed = 0;
var failures = new List<(string Test, string Message)>();

foreach (var type in testTypes)
{
    var instance = Activator.CreateInstance(type);
    var methods = type.GetMethods()
        .Where(m => m.GetCustomAttribute<FactAttribute>() is not null)
        .OrderBy(m => m.Name);

    foreach (var method in methods)
    {
        var testName = $"{type.Name}.{method.Name}";
        try
        {
            var result = method.Invoke(instance, null);
            if (result is Task task) await task;

            Console.WriteLine($"  PASS  {testName}");
            passed++;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            Console.WriteLine($"  FAIL  {testName}");
            failures.Add((testName, tie.InnerException.Message));
            failed++;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  FAIL  {testName}");
            failures.Add((testName, ex.Message));
            failed++;
        }
    }
}

Console.WriteLine();
Console.WriteLine($"{passed} passed, {failed} failed");

if (failures.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("Failures:");
    foreach (var (test, message) in failures)
    {
        Console.WriteLine($"  {test}: {message}");
    }
}

return failed == 0 ? 0 : 1;
