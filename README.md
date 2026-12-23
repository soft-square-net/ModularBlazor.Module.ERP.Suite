# ERP suite playground

One small platform (PostgreSQL, identity, one WebApi, the Blazor client) with **all nine ERP modules** loaded from their build output, to try flows that cross modules.
The module repositories sit next to this folder; the platform comes from `../Platform` (or `-p:PlatformRoot=<path>/`). Docker must be running; stop other playgrounds first (same ports 5070/5080/5090).

```powershell
dotnet run --project ModularBlazor.Module.ERP.Suite --launch-profile dev
```

Sign in on http://localhost:5070 with the tenant `acme` as `acme-admin@modular.local` (the platform's dev account; it gets every `erp-*` permission). `editor@modular.local` (also in acme) gets `erp-finance.*`, to approve what the admin wrote. No watchers: rebuild and restart to see a change.

## Flows tried here

| Flow | Result |
| --- | --- |
| MasterData company, items, customer; Sales price list | works |
| CRM deal from a lead -> Create quotation -> customer made in MasterData -> draft quotation in Sales | works (2026-12-22) |
| Sales quotation -> accept -> order -> submit -> approve -> CRM deal moves to Won | works (2026-12-22) |
| Stock receipt (Inventory) -> ledger entry; order -> delivery (Inventory) -> cost of goods sold entry -> invoice (Finance) with VAT -> Sales shows delivered and invoiced | works (2026-12-22); stock value 180 = ledger account 1106 (300 in, 120 out) |
| Purchase order -> approve -> receipt against it (Inventory, `goods-received`) -> supplier bill matched to the order line (Finance, approved by a second user) -> Purchasing shows received and billed | works (2026-12-22); goods-received-not-invoiced nets to 0, price variance 40, input tax 75.60, payable 615.60, inventory 680 = stock value |
| HR employee + contract -> approved unpaid leave -> attendance closed (HR) -> payroll run calculated, approved by a second user, sent to Finance (`payroll-run`) -> entry | works (2026-12-22); Payroll took HR's attendance and unpaid leave (2 unpaid days), gross 5768.75 checked by hand, entry balances (expense 6818.75 = net 4180.53 + tax 972.22 + insurance 1666) |
| Order -> delivery -> invoice -> Reporting's *Sales by customer and item* | works (2026-12-23): SO-2026-000003, 3 PAPER at 100; the report shows revenue 300, cost 78.46 (3 x the stock's average cost 26.153846), margin 73.8%, nothing unassigned; Excel export and the Arabic page work. Sales' customer code equals Finance's party code, so the join holds |
| Bank account + opening journal, two invoices (one overdue), a part receipt, a bill, a December payroll run -> Reporting's *Cash flow forecast* | works (2026-12-23): opening cash 10,400, overdue 740 counted in week 1, 570 and the payroll 4,330.33 in week 2, the bill 912 in week 3, 31 January and 28 February payroll projected, closing -2,192.99 with the lowest balance flagged negative; read by a second user with company access; Arabic page renders. Every figure checked by hand |
| Payroll run for October approved and booked by Finance -> Payroll's `run-posted` event -> Reporting's *Payroll cost* | works (2026-12-23): one group *No department* with headcount 1, gross 6,000, employer insurance 1,125, total cost 7,125, employee insurance 660, tax 1,009.67, net 4,330.33 (all match the payslip); by department and by month agree; Arabic page renders with the one-person note. Departments themselves not tried: the Suite has no Organization module, so HR cannot set one |
| Posted sales invoice -> EInvoicing's copy | works up to ETA (2026-12-22): INV-2026-000001 arrived with net 400, tax 56, gross 456 and its VAT14 line; nothing is queued because the module is off. Sending to ETA's preproduction portal needs the company's own ETA client id/secret and certificate, so it stays an owner step |

## Found by running it

- The Suite has no Organization module, so employees have no department here; a live check of the per-department split needs Organization added to the Suite (the split is covered by Payroll's integration test only).
- Runs posted before the `run-posted` event existed (November, December) are not in the payroll cost report; replay (R5) is the answer.
- The Excel export needs the separate permission `erp-reporting.export`; the editor has only `read` and gets 403.

- Receipts and payments need Finance posting rules too: document type `receipt` role `receivable` (credit, the receivables control account) and `payment` role `payable` (debit, the payables control account); without them approving a receipt is refused with "There is no posting rule".
- Payroll's settings *Require attendance* and *Require second approver* can be switched off in the settings (saved with `version: null` the first time) to run a month by one person in a playground.

- **A module added later misses the past.** Reporting joined the Suite after the first invoice, so its report starts with the first document sent after it started (INV-2026-000001 and the item names are not in it). Replay of old events is slice R5's job.

- **Publish order audited (2026-12-22):** every command handler in Finance, Inventory, Purchasing, HR, Payroll and EInvoicing publishes before the save that commits it (Finance inside `ITransactions`, one `SaveChanges` after the publish); the places that publish after a save are inbox handlers, where the platform saves with the inbox row. Only CRM and Sales had the mistake (fixed). Regression tests with the real outbox were then added to all six (each proved to fail when a publish is moved after its save). A test must end the request after each handler (`ChangeTracker.Clear()`), or a later handler's save flushes an earlier unsaved outbox row and hides the wrong order.

- Payroll's `payroll-run` posting was rejected as `missing-rule` until the accountant added the five rules (all as written in Payroll's README: `salary-expense` debit, the other four credit; these are positive amounts, unlike the stock roles); *Send to Finance again* then posted it. The starter chart already has the payroll accounts (5101, 2104, 2105, 2106).
- In the HR and Payroll APIs a **new** row is saved with `version: null` (not 0): attendance rows, pay rows, insurance and tax rows, and Payroll settings before they are first saved. Sending 0 used to give a 409 "changed by someone else"; it now says the row is not saved yet and to send it without a version (fixed 2026-12-23). Finance's Posting screen now says stock document roles are all entered as Debit.
- Payroll's approval needs a second person (`requireSecondApprover`), so the suite grants the editor account `erp-hr.*` and `erp-payroll.*` too.

- A supplier bill must be approved by someone other than its writer (works as designed): the suite grants a second dev account Finance permissions for this. To switch user, sign out on the identity page (`http://localhost:5090/Account/Logout`), then sign in again.
- Rules a matched bill needs (`purchase-bill`): `payable` (credit), `tax-<code>` (debit), `goods-received` (debit, the same account the receipt's `goods-received` role uses) and `price-variance` (debit); mark the payables account as the **Payables** control account.

- **Posting rules are all debit.** A stock document's roles carry signed amounts (stock in positive, the other role negative; stock out negative, cost of goods sold positive) and a negative amount takes the other side of the rule. So every role of `stock-receipt`, `goods-received`, `goods-delivered` and `goods-returned` is entered as **Debit**; entering the counter role as Credit (as the Inventory README said) is refused as *unbalanced* by Finance. README corrected. Worth a hint on Finance's Posting screen.
- A new Finance chart needs the receivables account marked as the **control account** (`control: Receivables`) before an invoice can be approved.

- A handler that **publishes an integration event after `AddAsync`/`UpdateAsync`** loses the event: the repository saves on add/update and the outbox row is written by that save, so publish **before** it (MasterData does). Handlers run by the platform's inbox (event handlers) save afterwards and may publish at the end. CRM's opportunity events and Sales' order-approved event had this; fixed, and `EventsAreWrittenTests` in CRM uses the real outbox to catch it. Tests with a recording fake cannot see it.
- The HR and Payroll playgrounds set `ApiBaseUrl` under the section `EInvoicing`; their sections are `HR` and `Payroll` (fixed).
