using System.Text;
using FlashSaleExplorer.Infrastructure.Identity;

namespace FlashSaleExplorer.Api.Cli;

public static class AdminBootstrapCommand
{
    public const string CommandName = "bootstrap-admin";

    public static async Task<int> ExecuteAsync(IServiceProvider services, string[] args)
    {
        if (args.Any(a => a.StartsWith("--password", StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine("Error: Passing --password as a CLI argument is forbidden. Provide the password interactively or via standard input.");
            return 1;
        }

        string? email = null;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i].Equals("--email", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                email = args[++i];
            }
            else if (args[i].StartsWith("--email=", StringComparison.OrdinalIgnoreCase))
            {
                email = args[i]["--email=".Length..];
            }
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            Console.Error.WriteLine("Usage: bootstrap-admin --email <admin-email>");
            return 1;
        }

        var password = Console.IsInputRedirected
            ? await Console.In.ReadLineAsync()
            : ReadPasswordMasked("Enter initial administrator password: ");

        if (string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Error: Password cannot be empty.");
            return 1;
        }

        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
        var result = await service.CreateInitialAdminAsync(email, password);

        if (!result.Succeeded)
        {
            Console.Error.WriteLine($"Error: {result.Message}");
            return result.AlreadyExists ? 2 : 1;
        }

        Console.WriteLine(result.Message);
        return 0;
    }

    private static string ReadPasswordMasked(string prompt)
    {
        Console.Write(prompt);
        var buffer = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }

            if (key.Key == ConsoleKey.Backspace && buffer.Length > 0)
            {
                buffer.Length--;
                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                buffer.Append(key.KeyChar);
            }
        }

        return buffer.ToString();
    }
}
