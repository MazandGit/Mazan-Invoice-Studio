# AGENTS.md — Mazan Invoice Studio

## Project identity
- Product: Mazan Invoice Studio (مازندشت)
- Repository: `MazandGit/Mazan-Invoice-Studio`
- Default branch: `main`
- Active development line: read the current Arena branch/status and repository history; this file does not pin a feature branch.
- Application: Persian, RTL, offline-first Windows desktop invoicing and operational records/settlement for sorting businesses.
- Treat SQLite as the authoritative operational store. Excel is a secondary archive/export, not the accounting source of truth.

## Stack and compatibility constraints
- Desktop UI: WPF, .NET Framework 4.8, x64, C# 8.
- Domain/calculation core: .NET Standard 2.0.
- Build/test SDK: .NET SDK 8 (pinned by `global.json`).
- Persistence: SQLite through the existing `System.Data.SQLite.Core` dependency.
- Spreadsheet handling: existing ClosedXML dependency.
- Do not introduce a runtime dependency without checking net48 compatibility, offline installation, licensing, and deployment size.
- Preserve Windows 8.1 Pro x64 compatibility where feasible; it requires KB2919355 and .NET Framework 4.8. Windows 10/11 x64 are also targets.

## Start here
1. Read `README.md`.
2. Read `REPO_SETUP_FA.md` before using Codex Cloud or changing repository access.
3. For catalog work, read:
   - `docs/V070_USER_GUIDE_FA.md`
   - `docs/V070_ARCHITECTURE_FA.md`
   - `docs/V070_ACCEPTANCE_FA.md`
4. Inspect the current branch, recent commits, migrations, tests, and existing implementation before editing. Do not assume the default branch contains unreleased feature work.

## Build and test
- Solution: `src/MazandashtInvoiceStudio/MazandashtInvoiceStudio.sln`
- Local release entry point: `build-release.bat`
- PowerShell build/test/package script: `scripts/build-release.ps1`
- Core tests: `tests/MazandashtInvoiceStudio.Core.Tests/MazandashtInvoiceStudio.Core.Tests.csproj`
- CI workflow: `.github/workflows/windows-build.yml`
- Consult the current workflow for required CI stages; it includes Windows WPF build, Core and import tests, application self-test, screenshot provenance, idle responsiveness, x64 installer creation, install/uninstall and legacy-upgrade/data-preservation smoke, and artifact upload.
- Run the full Windows workflow for release validation. A successful local compile alone is not a release sign-off.
- Never claim physical printer testing or testing on the owner's machine unless it was actually performed.

## Data integrity and accounting invariants
- Do not replace real business/customer/financial data with fixtures or commit any real data.
- Keep self-tests isolated by setting `MAZAN_INVOICE_DATA_DIR` to a disposable temporary directory.
- Keep exact financial and weight values in decimal form; do not introduce floating-point calculations for money or tare.
- Preserve existing invoice snapshots. Editing current catalog definitions must not rewrite historic invoice lines, tare, price, loss, payment, tax, freight, or rounding snapshots.
- Separate physical product movement from financial settlement while preserving traceability to source transactions.
- Maintain the existing distinction between invoice, receipt/acceptance of goods, payment, and balance.
- Do not change currency units, rounding policy, or historical calculation semantics without an explicit migration plan and regression tests.

## Catalog model (introduced in v0.7; still foundational)
- `CargoTypes`: citrus/cargo type, default loss, default price, active state.
- `Baskets`: basket identity, exact empty tare in kg, color HEX, active state.
- `CargoBaskets`: allowed product combination, editable display name, active state.
- Product combinations are identified by cargo ID + basket ID. Do not create a duplicate parallel source of truth.
- In invoice entry, offer only active cargo, baskets, and active combinations.
- In management screens, retain visibility of inactive definitions so they can be edited/reactivated.
- Basket tare in product-combination editing is derived from the selected basket; do not let users type a conflicting tare.
- Prefer deactivation over physical deletion where a definition may be referenced by history.

## Database migrations
- Migrations must be ordered, idempotent, transactional where supported, and safe to retry.
- Create and verify a backup before schema/data changes; if backup creation fails, stop the migration.
- Do not mark a schema version complete until every migration step commits.
- Preserve legacy references as unknown when evidence is insufficient; never guess historical CargoId/BasketId mappings.
- Add migration tests for existing v0.6 data and explicit tests for rollback/failure paths where practical.

## UI and localization
- User-facing application text must be Persian, correctly written, and RTL.
- Keep the established visual language and keyboard workflows; avoid unrelated redesigns.
- Use explicit add-row, preview/validation, and commit actions for bulk definition/import workflows.
- Make validation errors actionable and visible; do not silently discard rows.
- Preserve accessibility, keyboard navigation, and predictable focus behavior.

## Security and repository hygiene
- Never commit API keys, passwords, tokens, customer records, databases, exports, backups, logs, or generated installers.
- Keep `.gitignore` exclusions for local databases, spreadsheets, archives, and build outputs.
- Use least privilege for GitHub/Codex integrations. Keep this repository private unless the owner explicitly approves a visibility change.
- Do not change repository ownership, collaborators, GitHub App installations, secrets, branch protection, or visibility without explicit owner approval.
- Do not force-push or rewrite shared history.

## Pull requests and delivery
- Work on a feature branch; do not commit directly to `main` for feature work.
- Before a PR: inspect the diff, run relevant tests, ensure the latest CI run is green for the exact head SHA, and update user documentation.
- A release must identify its exact commit SHA and artifact provenance.
- Report separately: implemented, CI-tested, not tested on physical hardware, remaining limitations, and owner actions required.
- Do not describe a draft PR or an unmerged feature branch as released in `main`.
