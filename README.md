# AD.INTEGRATIONS.PHISHTAIL

`AD.INTEGRATIONS.PHISHTAIL` is a standalone `.NET 8` console application that connects to a client Microsoft Entra tenant, reads all `user` members from a configured group, and saves the result as a CSV file.

## Scope

- Namespace: `AD.INTEGRATIONS.PHISHTAIL`
- Runtime: `.NET 8`
- Output: CSV file in a configured folder
- Deployment: Dockerized for Ubuntu VM deployment with `git pull` and `docker compose up -d`

## Required Microsoft Graph Permissions

The Entra application should have application permissions such as:

- `GroupMember.Read.All`
- `User.Read.All`

Admin consent must be granted in the client tenant.

## Configuration

Use either:

- `appsettings.local.json` copied from `appsettings.sample.json`
- environment variables from `.env`

Required variables:

- `ADG_TENANT_ID`
- `ADG_CLIENT_ID`
- `ADG_CLIENT_SECRET`
- `ADG_GROUP_OBJECT_ID`
- `ADG_OUTPUT_CSV_PATH`

Example `.env`:

```bash
cp .env.example .env
```

## Local Run

If running locally, use the required Canada-based VPN exit point. The preferred runtime target is an Ubuntu VM.

```bash
"$HOME/.dotnet/dotnet" restore
"$HOME/.dotnet/dotnet" run --project /Volumes/ADG/Cybersecurity\ Awareness\ Training/ad-integrations-phishtail/AD.INTEGRATIONS.PHISHTAIL.csproj
```

The default file path is `output/employees.csv`.

## Docker Run

```bash
cp .env.example .env
docker compose build
docker compose up -d
docker compose logs -f
```

The CSV is written to the mounted `output/` folder on the host.

## Ubuntu VM Deployment Flow

On the development machine:

```bash
git add .
git commit -m "Initial commit: AD.INTEGRATIONS.PHISHTAIL CSV exporter"
git push
```

On the Ubuntu VM:

```bash
git pull
cp .env.example .env
docker compose up -d --build
docker compose logs -f
```

## Security Notes

- Never commit the real client secret.
- Store production credentials in `.env` or VM environment variables.
- The temporary client secret expires on May 28, 2026.
- A certificate-based credential is preferred for production.
