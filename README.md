# Finance coach

Imports CSV bank statements, sorts spending into categories, compares months, and uses Claude to explain where the money went.
It runs on your own computer. ASP.NET Core Blazor (.NET 10), EF Core and SQLite.

## Run it

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
2. In this folder, run `dotnet run --project src/FinanceCoach`.
3. Open http://localhost:5093 and create an account. Use the made-up data link on the Statements page to try it without a real statement.

Run the tests with `dotnet test`.

## Turn on the AI explanation (optional)

Everything else works without it. Sign in or give the app an Anthropic API key, then restart it:

```
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

To keep a key for this app only, outside the source code:

```
dotnet user-secrets set "Anthropic:ApiKey" "your-key" --project src/FinanceCoach
```

Each press of "Explain with AI" is one paid request to `claude-opus-5-6`. Change the model in `appsettings.json`.
The request holds monthly totals, category names and the size of large payments. It never holds descriptions, account names
or the statement file. The dashboard shows the exact text under "What the AI sees". This model needs 30-day data retention at Anthropic.

## Statement files

- The file needs a header row with a date, a description, and either debit and credit columns or one amount column.
- Dates are read day first (03/12 is 3 December) unless a date in the file can only be month first.
- Rows the app can't read are listed after the import, not guessed.
- Excel and PDF files aren't supported yet. Save them as CSV.

## Where things are

| To change | Edit |
|---|---|
| Merchants and categories | `Services/Categorizer.cs` |
| Column names from a new bank | the lists at the top of `Services/StatementParser.cs` |
| Totals, comparisons, repeating payments | `Services/SpendingAnalyzer.cs` |
| The coach's instructions | `Services/CoachService.cs` |
| AI request limits | `Coach` in `appsettings.json` |
| Currency symbol and digit grouping | `Money` in `appsettings.json` |

Your data is in `src/FinanceCoach/App_Data/finance.db`, unencrypted. Git ignores it.

## Accounts and hosting

Each person signs in and sees only their own data. On your own computer, the first account you create is the only one,
unless you set `Accounts:InviteCode`. Transactions from the version without accounts go to that first account.

To put the app online, follow [DEPLOY.md](DEPLOY.md). It covers HTTPS, backups and the limits on AI requests.
