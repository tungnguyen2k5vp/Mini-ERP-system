# TungOS isolated MiniErp backend

MiniErp is active and maintained (MES/UI audit December 2), not an archive. Installed .NET 10.0.102 and integrated `lpc:localhost` SQL Server support an isolated backend profile. `PROFILE_NOT_IMPLEMENTED` was an engineering gap rather than a user/environment blocker.

Source changes are limited to `backend/src/MiniErp.Api/Program.cs` and new `TungOsTestHost.cs`; runnable isolated check is `scripts/check-tungos-test.py`. Existing startup behavior remains unchanged unless `TUNGOS_TEST_MODE=1` or the explicit new initialize flag is supplied. No ERP business features/frontend/dependencies/project files were changed.

Opt-in contract:

- Windows only; integrated SQL via exactly `lpc:localhost`, database `MiniErp_Test_TungOS_<32 lowercase hex>`.
- `TUNGOS_TEST_ROOT` is an existing runtime without reparse ancestors; serve requires real `keys` directory and `database-owner.txt` matching the database. The caller creates a private runtime/keydir using native ACL helper, rather than any application dependency tree.
- Invoke `dotnet <reviewed DLL> --urls http://127.0.0.1:<port>`; a single explicit loopback URL is required. Supply fresh `Auth__SigningKey` (Base64 >=32 bytes), `Auth__PublicOrigin=https://127.0.0.1:<port>`, `ASPNETCORE_ENVIRONMENT=Testing` and the isolated `ConnectionStrings__Erp`.
- `--tungos-initialize` is a separate one-time operation, requiring an empty runtime and absent DB. It performs atomic CREATE DATABASE before applying the existing 14 migrations and provisioning only roles plus a synthetic administrator. Existing DBs are refused before migration/provisioning. Ordinary `--migrate`, `--seed`, `--provision-admin` are refused in opt-in mode. Serve has no provisioning path.
- DataProtection keys use the isolated directory, application name equals the synthetic database, Windows current-user DPAPI encrypts keys; the assistant is forcibly disabled. No hosted/background services were found in startup.
- GET `/health/live` checks liveness; `/health/ready` checks SQL connectivity and absence of pending migrations. Normal API auth/permissions remain in force.

Final build: `D:/ReactJS/.tungos-test/minierp-67554c7db99a4dee81670f9d5e0bf9f4/build/bin/MiniErp.Api/debug`, built from a new retained source copy using `--artifacts-path` and existing local NuGet cache. Build passed with zero warnings/errors. Exact command/log and complete reviewed runtime file pins are under that base; `reviewed-runtime.json` confirms both changed source files match the built copy. API DLL SHA256: `b35240ecbc0d222b4f92d2ad9d36582eef2916a036a70c518a83f276878d78f3`.

Final actual run PASS: `.work/tungos-test-5067fc075b4b4a3eb85500f87c31e6f3/result.json`. It verified fresh synthetic DB initialization, existing DB initialization refusal with unchanged migration/user/row counts, ordinary seed refusal, user DB name refusal before connection, SQL readiness, anonymous catalog401, synthetic login/me/catalog200, encrypted isolated key files and owned process stop with closed port. Retained DB: `MiniErp_Test_TungOS_bb8fb1577aa848d4b09afc2628c5e3c1`. No secret/token is saved in result artifacts; the synthetic credential was generated in process memory.

Earlier retained check attempts uncovered two harness assumptions: identity table is `auth.Users` rather than AspNetUsers, and login requires existing `X-MiniErp-Session:1` first-party header. Both were corrected in the check; final source run passed. Earlier build had a platform warning, corrected with explicit Windows guard; final build has none. All scratch databases/source copies/artifacts remain; no delete/cleanup/default build or user-DB operation occurred. Main TungOS Core/data were read-only. This check owns no remaining running processes.

Git/hash baseline: `D:/ReactJS/_tungos_audit-20261208/minierp-baseline-5ed4845ca5674dd0b654bc3422a867c2.json`. Existing local modifications remain; final fresh Git snapshot is in reviewed-runtime.json. Managed profile/Orchestrator wiring is owned by the operations agent. No frontend changed, so browser/UI regression was not run for this backend-only contract; full ERP business regression was not rerun.
