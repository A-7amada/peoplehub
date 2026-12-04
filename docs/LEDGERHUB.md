# LedgerHub link (D2)

The PeopleHub side of the payroll-ledger contract with LedgerHub. Contract: [contracts/v1/events.json](contracts/v1/events.json) v1.1 (byte-identical copy of the LedgerHub original). LedgerHub side: ADR-003 in the LedgerHub repo.

## What flows

| Event | Direction | When |
|---|---|---|
| `employee.upsert` | PeopleHub -> LedgerHub | Any employee save (domain event after the save commits), plus "Sync all employees now" for backfill |
| `employee.terminate` | PeopleHub -> LedgerHub | Status changes to Terminated, Resigned or Retired |
| `costcentre.upsert` | PeopleHub -> LedgerHub | On demand, so payroll lines resolve their cost centre |
| `payroll.posted` | PeopleHub -> LedgerHub | A payroll run is finalized; a correction (higher calculation version) posts again and LedgerHub reverses the earlier journal |

Cost centres created in LedgerHub flow back through a signed outbox PeopleHub must pull; that pull endpoint is not built on the LedgerHub side yet, so PeopleHub pushes its own cost centres for now. Advances, loans and expense-claim event types are a v1.2 contract proposal, not in v1.1.

## Delivery (US-D2-001, US-D2-007)

Events go through the existing transactional outbox (ARC-007): enqueue inside the business transaction, a PerfWorker job (`IntegrationOutbox`, every 15 minutes per tenant) delivers due events, failures retry with 2^n backoff and dead-letter after 5 attempts. LedgerHub being down or asleep never blocks payroll. Delivery headers per the contract: `X-LedgerHub-Key-Id`, `X-LedgerHub-Key`, `X-LedgerHub-Signature` = hex HMAC-SHA256 of the raw body with the signing secret. A missing or disabled link drops events instead of retrying them.

## Pairing and secrets

1. A LedgerHub admin creates a one-time pairing code (valid 24 hours).
2. PeopleHub admin (AdmSettings) opens Integrations, enters the LedgerHub address, the company id and the code, and pairs. PeopleHub calls `POST /api/v1/pair` and receives `keyId`, `apiKey`, `signingSecret` once.
3. The key and secret are written into encrypted columns (`FieldCipher`, key from `FIELD_ENCRYPTION_KEY`). They are never shown, logged or audited; the page shows only the address, company id, pairing date and last delivery.
4. Rotation: create a new pairing code on the LedgerHub side and pair again ("Rotate key"); the old key stops working immediately on the LedgerHub side.

## Account mapping (US-D2-002)

Each payroll component maps to a LedgerHub account code on the Integrations page. A run cannot be posted while a component it uses has no mapping: the posting is recorded as `MappingMissing` with the component list, the admin fixes the mapping and retries with "Post now". Mapping changes are audited. The codes must match what the LedgerHub tenant expects (their `payroll.map.COMPONENT` settings, defaults in their `PayrollEventPoster`).

## The journal model (US-D2-003)

One balanced journal per run and calculation version, `debits == credits` enforced before enqueue:

- Debits (expense), per cost centre when the line carries one: `basic`, `allowances`, `overtime`; plus `employerInsurance` at company level.
- Credits (liability) at company level: `employerInsuranceDue`, `employeeInsurance`, `tax`, `advances`, `loans`, `netPayable`.

Field mapping from a PayrollLine:

- `basic` = Basic − AbsenceDeduction − LateDeduction − FixedDeduction − OtherDeduction (earned basic; the contract has no component for those deductions, so they reduce the expense side and the journal balances by construction).
- `allowances` = Allowances + Bonus + MissionAllowance.
- `overtime` = Overtime.
- `employerInsurance` = clamp(Basic + Allowances, InsuranceMin, InsuranceCap) x EmployerInsuranceRate (18.75%, a demo value pending specialist review like the rest of the pack). `employerInsuranceDue` is the same amount, the liability side.
- `employeeInsurance` = Insurance (the 11% employee share).
- `tax` = Tax + Martyrs.
- `advances` = AdvanceInstallment. `loans` is unused (PeopleHub has no loans); zero lines are omitted.
- `netPayable` = Net. The sum of the credits always equals the sum of the debits exactly (decimal arithmetic on rounded line values).

Idempotency key = tenant + run + calculation version, so a replayed finalize cannot double-post. A reopened, recalculated and re-finalized run posts with the higher version; LedgerHub reverses the earlier journal and posts the new one (their `PayrollEventPoster`).

## Reconciliation (US-D2-006)

Each posting attempt writes a `LedgerPayrollPosting` row (run, version, status, PeopleHub total debit and net payable, detail). The Integrations page lists them. Statuses: `Off` (no enabled link), `MappingMissing`, `Queued`, `Delivered`, `Duplicate`, `Failed`. Delivery acknowledgement shows on the link status ("last delivery"). A LedgerHub read-back totals API does not exist yet, so reconciliation is against delivery acks plus PeopleHub totals, not against ledger-side totals.

## Tenancy

The link, mappings and postings are tenant-scoped like everything else; `IntegrationEvent` carries the tenant explicitly and the outbox worker runs per tenant, so one tenant's events can only ever go to that tenant's LedgerHub company (TC-D2-007).

## Production rollout

The `LedgerHubD2` migration adds three tables (`LedgerHubConnection`, `LedgerAccountMapping`, `LedgerPayrollPosting`) and makes the outbox tenant column explicit. Run it as the Neon owner before the Render deploy, grant the app role (`GRANT SELECT, INSERT, UPDATE, DELETE ON ... TO ph_app_rls` for the three tables), then re-apply docs/architecture/rls/postgres-rls.sql so the new tables get their policies (117 -> 120). See docs/STAGING.md for the general rollout shape.
