# Finance Coach

See where your money went. Import a bank statement as CSV, and Finance Coach sorts your spending into categories, compares it with last month and can explain the month in plain language with AI.

It runs on your own computer or your own server. The defaults suit Bangladesh (taka, lakh grouping, local shops such as Shwapno, Foodpanda and Daraz), and all of them can be changed.

![The dashboard: total spent, a summary of the month, spending by category, spending by month and a list of transactions](docs/screenshots/dashboard.png)

<sub>All screenshots use the made-up sample data that comes with the app.</sub>

## Features

- **Reads statements from different banks.** It finds the header row and the date, description and amount columns by name. Rows it can't read are listed, not guessed.
- **Skips duplicates.** Statements for the same account can overlap without counting anything twice.
- **Learns your merchants.** Correct a category once, and the app applies it to that merchant from then on.
- **Compares fairly.** An unfinished month is compared with the same days of the month before.
- **Finds repeating payments,** such as rent and subscriptions.
- **Explains the month with AI (optional).** Claude receives totals and payment sizes, never your descriptions, account names or files.
- **Keeps people's data separate.** Each person signs in and sees only their own transactions.
- **Ready to host.** Docker, automatic HTTPS, daily backups, invite codes and limits on AI requests are included.

<table>
  <tr>
    <th>Import a statement</th>
    <th>On a phone</th>
  </tr>
  <tr>
    <td valign="top"><img src="docs/screenshots/statements.png" alt="The Statements page, with an import form and a list of imported files" width="560"></td>
    <td valign="top"><img src="docs/screenshots/phone.png" alt="The dashboard on a phone" width="220"></td>
  </tr>
</table>

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
git clone https://github.com/dnsakibss/FinanceCoach.git
cd FinanceCoach
dotnet run --project src/FinanceCoach
```

Open http://localhost:5093 and create an account. To look around without a real statement, go to **Statements** and choose **Load four months of made-up data**.

On your own computer, only the first account can be created. To allow more, set `Accounts:InviteCode` in `appsettings.json`.

## Turn on the AI explanation

Everything else works without this step. Sign in or provide an Anthropic API key, then restart the app:

```
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

Or keep a key for this app only, outside the source code:

```
dotnet user-secrets set "Anthropic:ApiKey" "your-key" --project src/FinanceCoach
```

Each explanation is one paid request. By default, each person gets 5 a day and everyone together gets 100 a month.
The dashboard shows exactly what is sent under **What the AI sees**. The default model, `claude-opus-5-6`, requires 30-day data retention at Anthropic.

## Statement format

The file needs a header row with a date, a description, and either debit and credit columns or a single amount column. For example:

```csv
Transaction Date,Description,Debit (BDT),Credit (BDT)
01/12/2026,SALARY,,"85,000.00"
03/12/2026,HOUSE RENT,"25,000.00",
```

- Dates are read day first, unless a date in the file can only be month first.
- Excel and PDF files aren't supported. Save them as CSV first.

## Put it online

[DEPLOY.md](DEPLOY.md) explains how to run it on an Ubuntu VPS with your own domain. After Docker is installed, one script asks for the domain and starts the app with HTTPS.

## Settings

Change these in `src/FinanceCoach/appsettings.json`. On a server, set the domain, invite code, API key, AI limits and number of backups in `.env` instead.

| Setting | Default | What it does |
|---|---|---|
| `Money:Symbol` | `৳` | Currency symbol |
| `Money:LakhGrouping` | `true` | Writes 1,23,456 instead of 123,456 |
| `Accounts:InviteCode` | empty | Code people need to sign up. When empty, only one account can be created. |
| `Coach:PerUserPerDay` | `5` | AI explanations for each person a day |
| `Coach:TotalPerMonth` | `100` | AI explanations for everyone a month |
| `Backups:Keep` | `14` | Number of daily backups to keep |
| `Anthropic:Model` | `claude-opus-5-6` | Claude model for the explanations |

## Privacy and security

- Your data stays in one SQLite file, `src/FinanceCoach/App_Data/finance.db` when you run it from source. Daily copies go in the `backups` folder beside it.
- The database and backups aren't encrypted, and whoever runs the server can read them.
- Only the monthly summary goes to Anthropic, and only when someone asks for an explanation.
- Git ignores the data, the backups and `.env`.

## Development

Built with ASP.NET Core Blazor, EF Core, SQLite, ASP.NET Core Identity, and Docker with Caddy.

```
dotnet test
```

| To change | Look in |
|---|---|
| Merchants and categories | `Services/Categorizer.cs` |
| Column names for another bank | `Services/StatementParser.cs` |
| Totals, comparisons and repeating payments | `Services/SpendingAnalyzer.cs` |
| Instructions for the AI | `Services/CoachService.cs` |
| Pages | `Components/` |

These paths are inside `src/FinanceCoach`. The tests are in `tests/FinanceCoach.Tests`.

If a statement from your bank doesn't import, open an issue with its header row and one made-up line. Please don't post real transactions.
