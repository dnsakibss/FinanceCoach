#!/bin/sh
# Starts the site, or updates it after you change the code or .env.
set -eu
cd "$(dirname "$0")"

if [ ! -f .env ]; then
    printf 'Domain, for example money.example.com: '
    read -r domain
    printf 'Anthropic API key (press Enter to skip): '
    read -r key
    [ -n "$domain" ] || { echo "A domain is needed."; exit 1; }
    code=$(od -An -N8 -tx1 /dev/urandom | tr -d ' \n')
    umask 077
    awk -v d="$domain" -v c="$code" -v k="$key" '
        /^DOMAIN=/ { print "DOMAIN=" d; next }
        /^INVITE_CODE=/ { print "INVITE_CODE=" c; next }
        /^ANTHROPIC_API_KEY=/ { print "ANTHROPIC_API_KEY=" k; next }
        { print }' .env.example > .env
    umask 022
fi

mkdir -p backups
docker compose build
docker compose run --rm --no-deps --user root --entrypoint sh app -c 'chown "$APP_UID" /backups && chmod 700 /backups'
docker compose up -d

echo
echo "Running at https://$(sed -n 's/^DOMAIN=//p' .env)"
echo "Invite code for new accounts: $(sed -n 's/^INVITE_CODE=//p' .env)"
