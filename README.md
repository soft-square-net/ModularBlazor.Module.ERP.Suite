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
| Reporting's *Owner dashboard* beside the module screens (admin account, company HQ) | works for what Reporting received (2026-12-23); seven tiles, Arabic page renders, each link opens its module screen (cash flow, ageing, sales, stock value, payroll cost, opportunities). Tied out: cash 10,400 = Finance bank account 1102; pipeline 5,000 open / 2,250 weighted / 2 deals = CRM's pipeline (after two stage moves, see below); payroll 7,125 = the October run. **Not tied out, history before Reporting subscribed:** receivables 1,310 vs Finance 2,108 (missing INV-2026-000001 456 and 000002 342); payables 912 vs 1,527.60 (missing BILL-2026-000001 615.60); sales this month 1,800 vs 2,200 net (one 400 invoice missing); stock value 300 vs Inventory 901.54 (only the receipt posted during the walk). R5's replay has to close all four |
| Replay (R5): MasterData, Inventory, Sales, CRM, Payroll, then Finance (and `sales-posted` named) -> Reporting's dashboard | works (2026-12-23): sent MasterData 1 company + 2 items, Inventory 5 stock documents + 2 deliveries, Sales 3 orders, CRM 3 opportunities, Payroll 3 posted runs, Finance 1 bank account + 2 bills + 1 receipt/payment + 16 journal entries + 4 invoices. Every tile then equals its module: receivables 2,108 and payables 1,527.60 = Finance ageing (overdue 1,196 and 615.60), sales 2,200 net = the four invoices, stock 901.54 = Inventory = ledger 1106, pipeline 5,000 / 2,250 / 2 deals, cash 10,400, payroll 2026-10 7,125, 2026-11 6,818.75, 2026-12 7,125. A second full replay changed no figure (dashboard, cash-flow totals identical). EInvoicing kept the replayed invoices as copies and queued none |
| Posted sales invoice -> EInvoicing's copy | works up to ETA (2026-12-22): INV-2026-000001 arrived with net 400, tax 56, gross 456 and its VAT14 line; nothing is queued because the module is off. Sending to ETA's preproduction portal needs the company's own ETA client id/secret and certificate, so it stays an owner step |

## Found by running it

- The Suite has no Organization module, so employees have no department here; a live check of the per-department split needs Organization added to the Suite (the split is covered by Payroll's integration test only).
- Runs posted before the `run-posted` event existed (November, December) are not in the payroll cost report; replay (R5) is the answer.
- The Excel export needs the separate permission `erp-reporting.export`; the editor has only `read` and gets 403.

- **Dashboard walk (R4):** the editor account has no CRM or Inventory permission (403), so use `acme-admin@modular.local` to create data there. CRM's opportunity API takes the stage as `stage` (not `stageCode`) when moving, and ignores a stage on create (always New). An older opportunity only reaches Reporting after its next change (the walk moved O-000001 and created O-000003: the tile showed 4,000 / 1 deal until the older one was moved).
- **The stock tile cannot see missing history.** It says "1 stock document; 1 without a value yet", which counts only documents Reporting knows; documents it never received (older receipts and issues) are invisible, so 300 against 901.54 looks complete except for that line. Replay (R5) is the fix; a tie-out against Finance's inventory control account on the page would make the gap visible, if wanted.
- One open question for R5: invoice INV-2026-000002 (342, dated 2026-12-23) is in Reporting's sales report but not in its receivables, while INV-2026-000001 is in neither. The receivable comes from Finance's `sales-posted` event and the sale from Sales' event, so the two can differ; the replay should show whether this is only history or a real miss.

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
