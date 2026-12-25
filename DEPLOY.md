# Put it on a VPS

You need:

- An Ubuntu server with a public IP address and at least 2 GB of memory (the build is the heavy part).
- A domain or subdomain. A free one, such as DuckDNS, works too.

## 1. Point the domain at the server

At your domain provider, add an **A record** with the server's IPv4 address. Add an AAAA record only if the server has working IPv6.

## 2. Prepare the server

Sign in with `ssh root@SERVER_IP`, then:

```
curl -fsSL https://get.docker.com | sh
ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443 && ufw --force enable
apt-get install -y unzip
```

If the provider has its own firewall page, open ports 22, 80 and 443 there too.

## 3. Copy the app and start it

From your own computer: `scp FinanceCoach.zip root@SERVER_IP:/opt/`

On the server:

```
cd /opt && unzip FinanceCoach.zip && cd FinanceCoach
sh setup.sh
```

It asks for the domain and an optional Anthropic API key, then prints the site's address and an **invite code**.
Open the address, choose "Create an account" and enter the code. Share the code only with people who should have an account.
The first visit can take a minute while the HTTPS certificate is issued.

## Everyday jobs

Run these in `/opt/FinanceCoach`.

| Job | Command |
|---|---|
| Change the invite code, API key or AI limits | edit `.env`, then `sh setup.sh` |
| See what the app is doing | `docker compose logs -f app` |
| Reset someone's password | `docker compose exec app dotnet FinanceCoach.dll reset-password name@example.com` |
| Back up right now | `docker compose exec app dotnet FinanceCoach.dll backup` |
| Go back to a backup | `sh restore.sh finance-2026-12-25.db` |
| Install a new version | back up, unzip the new version over this folder, then `sh setup.sh` |

Don't run `docker compose down -v`. The `-v` deletes the database.

## Backups

The app writes one backup a day to `backups/` and keeps the newest 14 files. They hold everyone's transactions, unencrypted.

They are on the same server, so they don't help if the server is lost. Copy them somewhere else regularly, for example from your own computer:

```
scp "root@SERVER_IP:/opt/FinanceCoach/backups/*.db" .
```

## What it costs in AI requests

Each user gets 5 explanations a day, and everyone together gets 100 a month. Change both in `.env`.
Set a monthly spend limit in the [Claude Console](https://platform.claude.com/) as well, as a second safeguard.

## Limits to know about

- The app sends no email, so addresses aren't verified and password resets go through you.
- As the server's owner, you can read everyone's data. Tell the people you invite.
- It is built for one server and a small group, because the database is SQLite.
