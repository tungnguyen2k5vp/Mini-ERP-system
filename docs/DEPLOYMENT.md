# Local deployment and CI

The PowerShell development workflow uses the existing Windows SQL Server instance. Docker Compose is a separate **local development** option with its own SQL data volume. These recipes do not establish production readiness.

## Existing Windows development workflow

Install the .NET SDK selected by `global.json`, Node.js 24, and a dedicated SQL Server development instance. From the repository root:

```powershell
.\scripts\setup.ps1
.\scripts\migrate-db.ps1
.\scripts\seed-demo.ps1
.\scripts\start-dev.ps1
```

The frontend is http://localhost:5186; the API listens on http://127.0.0.1:5168. Credentials remain in the ignored `.work/dev.env.json`. Logs are `.work/api.log` and `.work/frontend.log`. Use `scripts/stop-dev.ps1` before restarting or using the same frontend port for Docker. Startup preserves the database.

`scripts/test-all.ps1` uses only `MiniErp_Test` by default. `MINIERP_TEST_CONNECTION` may select another isolated `MiniErp_Test_*` database; the script rejects other database names. The Windows scripts intentionally configure local Windows Authentication. For other hosts, pass configuration directly to the executable rather than sourcing `local-env.ps1`.

## Docker development

Requirements: Docker Engine with Linux containers, Compose supporting `service_completed_successfully`, at least 2 GB available for SQL Server (4 GB+ overall recommended), and an x86-64 host supported by the SQL Server Linux image. The SQL Server Developer image is for development/test use.

Copy `.env.example` to the ignored `.env`, then fill every blank value with independently generated credentials. Do not commit this file. Required configuration:

| Variable | Requirement |
| --- | --- |
| `MSSQL_SA_PASSWORD` | Strong SQL administrator password, 16+ characters; avoid semicolon, quote and dollar sign because it is used in a connection string. |
| `ERP_DB_PASSWORD` | Separate runtime SQL password: 16-128 letters/digits or `@%_+=:,.-`, including uppercase, lowercase, digit and symbol. The provisioner validates the alphabet before using a SQL literal. |
| `ERP_SIGNING_KEY` | Base64 of at least 32 cryptographically random bytes. |
| `ERP_ADMIN_EMAIL` | Development administrator email. |
| `ERP_ADMIN_PASSWORD` | Strong unique development administrator password meeting Identity rules. |
| `ERP_PUBLIC_ORIGIN` | Exact browser origin without trailing slash; default `http://localhost:5186`. |

Quote values in `.env` with single quotes when they contain characters with Compose interpolation meaning. Compose fails before starting when required values are missing. The API additionally validates signing-key length, origin and administrator credentials. Do not print `docker compose config` without `--quiet`, because expanded configuration contains secrets.

```powershell
docker compose config --quiet
docker compose up --build -d
docker compose ps --all
Invoke-WebRequest http://localhost:5186/health/live
Invoke-WebRequest http://localhost:5186/health/ready
```

Open http://localhost:5186 and sign in using `ERP_ADMIN_EMAIL` / `ERP_ADMIN_PASSWORD`. Check the dashboard, a purchase receipt, sales shipment and finance allocation through the ordinary UI. Refresh a nested route such as `/bao-cao` to verify the SPA fallback.

The dependency sequence is explicit:

1. `sql` starts with a persistent `sql-data` volume and a real `SELECT 1` healthcheck.
2. One-shot `migrate` applies existing EF migrations and idempotently seeds the development catalog/stock using the SQL administrator credential. It exits instead of serving requests.
3. One-shot `provision` creates/updates the dedicated `minierp_app` login and grants only the schema operations used by the application.
4. `api` starts with that runtime login, without administrator credentials or migration flags. Its readiness check requires SQL connectivity and no pending migrations.
5. Unprivileged `web` serves the built SPA and proxies `/api/` and `/health/` to the private API. Its healthcheck requests both the SPA and database readiness endpoint.

Only `127.0.0.1:5186` is published. SQL and API have no host port. API and web run without root, drop Linux capabilities and disable privilege escalation. Runtime SQL has no DDL grant, no finance/audit update or delete grant, and only the auth module receives delete permission for role membership/claim changes. The assistant schema receives SELECT/INSERT/UPDATE for conversation, turn, feedback and dispatch history, with no DELETE or DDL. Migration access to `sa` is isolated to the one-shot service; SQL itself and the provisioner necessarily also receive the administrator credential.

This recipe deliberately sets `Development` to support loopback HTTP and development seed data. It is unsuitable for public hosting unchanged. SQL transport uses a trusted development certificate. A real deployment needs reviewed TLS termination, forwarded-header trust, certificate validation, managed secrets, image digests/update policy, backups, restricted network exposure and separately approved migration execution.

To inspect startup failures, use `docker compose logs migrate provision api web`. Do not share logs or environment inspection output without checking for secrets. `docker compose down` stops services and preserves the named SQL volume. Do not add `--volumes` unless intentionally destroying that disposable development database. Changing the SA password in `.env` does not rotate the password stored in an existing SQL volume; rotate it explicitly using SQL Server administration. The provisioner can rotate the restricted runtime login password during the next startup.

## Production review template — not deployed

`compose.production.yaml` is a standalone runtime configuration, not an overlay on development Compose. It contains only API and HTTPS nginx services. It neither creates a SQL Server nor publishes a database/API port, applies migrations, seeds data or creates an administrator. Use a correctly licensed external SQL Server for actual production; the bundled Developer image remains development/test only. Use reviewed immutable API/web image digests built from the existing Dockerfiles; no images are published by these templates.

Copy `deploy/production.env.example` to a protected file **outside the repository**. Fill the signing key, dedicated runtime SQL credential, database DNS/name, immutable images and absolute PEM certificate/key paths there. Keep permissions restricted to the deployment operator. Secrets are passed through native server environment configuration; Docker administrators can inspect container environment, so never share expanded Compose configuration or inspection output. The assistant provider is explicitly disabled and no provider credential is supplied.

The runtime defaults to `127.0.0.1:5443`; exposure beyond loopback requires separate target/network authorization. `ERP_PUBLIC_ORIGIN` must be the exact canonical HTTPS browser origin, including a nonstandard port and omitting a trailing slash or an explicit default `:443`. Match `ERP_PUBLIC_HOST`, the certificate DNS names and the externally reached port. HTTPS nginx terminates TLS 1.2/1.3, serves the SPA and proxies `/api/` on the same origin. The TLS key must be readable by container UID/GID 101 without becoming world-readable. The mounted PEM files remain outside the image and repository.

API and nginx run as UIDs 1654 and 101, use read-only roots with a bounded writable `/tmp`, drop capabilities and disable privilege escalation. Nginx starts directly from its mounted static configuration. Only its assigned proxy IP is trusted by the API, with one forwarded hop; nginx overwrites client-supplied forwarding headers. Production uses a separate `10.236.87.0/28` network by default. If routing overlaps, change subnet/proxy/API addresses together and retain the single exact trusted proxy address. `AllowedHosts` restricts API hosts to the configured hostname and localhost for private health probes.

Both SQL connection strings fix `Encrypt=True;TrustServerCertificate=False;Persist Security Info=False`. Use a SQL DNS name matching its certificate and a chain trusted by the API image's operating-system certificate store. An internal CA requires a separately reviewed image with that CA installed; these templates do not install trust roots or bypass validation. SQL passwords may contain semicolons because the connection-string value is quoted, but must exclude double quotes. Provision a dedicated runtime login with the schema grants listed in `deploy/provision-runtime.sh`, including assistant SELECT/INSERT/UPDATE; do not grant it DDL, database ownership or administrator membership. That script itself is development-only: its bundled SQL/SA connection and `-C` are intentionally absent from the production path.

Migrations use the separate `compose.migration.yaml` and a separate protected environment copied from `deploy/migration.env.example`. The deployment principal must have only the DDL/data privileges required by the reviewed pending EF migrations and Identity role provisioning. Do not use `sa` or the runtime login. Its independent temporary signing key is configuration for a one-shot process, not the application's JWT key. Migration runs only `--migrate` in Production, without seed/admin/provider configuration. Back up and rehearse restore before an approved schema change; image rollback alone does not undo database migrations or posted facts.

These commands illustrate an approved operator run, not actions performed during template preparation:

```sh
docker compose --env-file /secure/minierp-runtime.env -f compose.production.yaml config --quiet
docker compose --env-file /secure/minierp-migration.env -f compose.migration.yaml config --quiet
# Only after target approval, recovery rehearsal and review of pending migrations:
docker compose --env-file /secure/minierp-migration.env -f compose.migration.yaml run --rm migrate
docker compose --env-file /secure/minierp-runtime.env -f compose.production.yaml up -d
```

First-administrator provisioning is a distinct authorized operation: supply `Seed__AdminEmail` and `Seed__AdminPassword` through the operator's protected environment, then run the migration service with `run --rm -e Seed__AdminEmail -e Seed__AdminPassword migrate --provision-admin`. Clear those bootstrap variables afterwards. They are not present in either checked-in runtime template. Avoid printing secrets or placing their literal values in command arguments.

API readiness checks connectivity and pending migrations. Nginx's private loopback HTTP probe checks the built SPA and API readiness; it does **not** validate public TLS, SNI, browser hostname or certificate renewal. Before exposing a target, verify the actual HTTPS URL with a normal trusted client (no insecure/skip-certificate option), check Secure/HttpOnly/SameSite session cookies and sign-in/refresh through nginx, confirm an untrusted forwarding header cannot change the trusted client, exercise a restricted role, and verify runtime SQL cannot perform DDL or delete assistant/financial history. Check nested SPA navigation and failure/recovery when SQL is unavailable. No HTTP host port is published by the production template.

At G preparation on 28 November 2026, both standalone files passed native `docker compose config --quiet` with validation-only values. Captured, undisplayed Compose JSON also passed checks for strict SQL encryption/certificate flags, non-SA principals, no runtime API port, exact proxy-IP agreement, loopback publication, read-only roots/capability drops, no seed and the disabled provider. The provisioner passed `bash -n` and an LF-byte check. Docker warned that its user config was unreadable; parsing exited successfully without contacting the engine. No production connection, container launch, image build, `nginx -t` or TLS handshake was performed for this template. The read-only filesystem, PEM ownership, external SQL certificate trust and actual HTTPS/proxy/session boundary still require an isolated or explicitly approved target run. Earlier development Compose evidence below does not establish those production properties.

On 29 November 2026, the follow-up nginx/container check was blocked before image inspection: Docker reported the missing `//./pipe/docker_engine` endpoint. Docker Desktop/services were not started and no images were pulled. No certificate or extra smoke script was created. `nginx -t`, production-template startup and TLS remain unverified; this blocker does not invalidate the offline Compose checks above. A later isolated syntax check can use an already available web image, a disposable self-signed certificate and `--add-host api:127.0.0.1 --network none` without contacting SQL or publishing a port. Such a certificate checks parsing/key loading only, not the actual production trust boundary.

## GitHub Actions

The runtime principal also needs `EXECUTE ON OBJECT::orders.PriceAtQuantity` for exact discounted/prorated values in the dashboard and sales reports. Table/schema SELECT does not grant execution of this scalar function. The provisioner grants only this function, not EXECUTE across the orders schema or DDL/financial-history writes. `SecurityBoundaryTests` reads the provisioner's actual grants, impersonates a transaction-local user, checks the calculation and restricted privileges, then rolls back the principal and changes.

`.github/workflows/ci.yml` runs on pushes, pull requests and manual dispatch. It requests only `contents: read`, cancels superseded branch runs and publishes no images or deployments. It generates fresh masked SQL, application and signing credentials inside each disposable job; no repository credential is required.

The job starts SQL Server on runner loopback, waits for an actual query, performs locked NuGet restore and `npm ci --ignore-scripts`, builds/tests the backend against `MiniErp_Test_CI`, and runs frontend lint/type checks/unit tests/build. Browser tests use a separately migrated and seeded `MiniErp_Test_Browser` database and the normal API/Vite entry points. The entire Playwright suite runs, including existing identity/catalog/inventory and purchasing/sales/finance/report flows and mobile accessibility checks.

The workflow builds the images and starts the full Compose stack on runner loopback. It verifies SQL readiness through nginx, signs in, reads stock and dashboard data through the restricted runtime SQL login and opens a nested SPA URL. Artifacts retain backend TRX results, API/web/SQL logs, Playwright reports and screenshots for seven days. Hosted runners discard their temporary container storage after each job.

## Verification status

- On 26 November 2026 the isolated `minierp-verify` project built both images and ran on Windows Docker Desktop. The migration and runtime provisioning services exited successfully. API and web readiness passed. Requests through port 5198 returned HTTP 200 for sign-in, eight dashboard metrics, 120 warehouse positions and the `/mua-hang` SPA route. The services were stopped and `minierp-verify_sql-data` was retained.
- The Ubuntu runner passed all stages, including image builds, migrations, browser tests and the Compose runtime checks. [GitHub Actions run 45761903008](https://github.com/tungnguyen2k5vp/Mini-ERP-system/actions/runs/45761903008)
- See the host checks, operating limits and backup/restore rehearsal in the [test report](TEST_REPORT.md).
