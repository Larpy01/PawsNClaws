# Paws N’ Claws project phase and status report

**As of December 3, 2026, Philippine time**  
**Current phase: Phase 9 - Customer Website and Shop Integration.** The project owner confirmed the database migrations and shop workflows. The Release build, standard automated suites, and isolated SQL Server tests passed. Final release acceptance remains open.

## Phase overview

| Phase | Scope | Status at this review |
| --- | --- | --- |
| 1 — Project Initialization | Solution, references, local and cloud database foundations, configuration, and build setup | Foundation in use |
| 2 — Employee Accounts and Access | Employee sign-in, roles, permissions, account management, and audit logs | Implemented |
| 2R — Engineering, Security, and Testing | Technical authentication, automated tests, and database verification | Foundation implemented, regression work ongoing |
| 3 — Products and Inventory | Product catalog, stock, batch receiving, quarantine, Stock Out approvals, evidence, and ledger | Implemented, with Local migration verification recorded |
| 4 — Customers and Pets | Staff profiles, pet records, search, consent, and edit history | User accepted, including migration |
| 5 — Grooming Catalog and Pricing | Services, packages, eligibility, pricing, estimates, and supplies | Core workflow implemented |
| 6 — Appointments and Grooming Visits | Scheduling, walk-ins, check-in, waivers, staff tasks, grooming, and pickup | Core workflow implemented |
| 7 — Home Grooming, Transport, and Deposits | Off-site requests, manual approval, scheduling, assignments, and deposit handling | Core workflow implemented, shop policies need confirmation |
| 8 — Retail POS and Deposit Reconciliation | Cash and manual online payments, inventory deduction, refunds, and deposit credits | Core workflow implemented, payment gateway deferred |
| **9 - Customer Website and Shop Integration** | **Bookings, online catalog, pickup ordering, customer accounts, and two-way workflow sync** | **Current. Database and workflow checks confirmed by the project owner. Release acceptance still in progress.** |

The recorded roadmap ends at Phase 9. Payroll, dashboards, SuperAdmin maintenance, reports, and related usability improvements were additional workstreams. Production rollout and acceptance are remaining Phase 9 work.

## Phase details

### Phase 1 — Project Initialization

The solution contains the customer Website, staff Local app, API, Domain, Application, Infrastructure, SyncWorker, and automated test projects. The architecture uses ASP.NET Core MVC, EF Core, SQL Server, and Identity. The staff and public applications use separate database contexts. The POS records shop transactions locally so the internet connection is unnecessary for ordinary in-shop cash operations.

### Phase 2 — Employee Accounts and Access

The staff app provides employee authentication, access boundaries by role, deactivation and reactivation, role changes, and audit history. The system distinguishes SuperAdmin maintenance access from business Admin, Manager, Cashier, Groomer, and InventoryStaff workflows. Technical sign-in and recovery are separate. Administrative actions have context-specific authorization, and prior role and active-session checks are documented.

### Phase 2R — Engineering, Security, and Testing

The project has xUnit unit and integration tests and opt-in SQL Server regression tests. Integration coverage includes authentication, role boundaries, persistence, inventory, billing, and customer website flows. The technical authentication notes document the separate session and recovery behavior. The NuGet audit script can report known advisories for restored dependencies, including transitive packages. See the current-branch results below. This run did not produce a fresh dependency audit.

### Phase 3 — Products and Inventory

Products support SKU, price, status, base unit, and online catalog eligibility. Inventory tracks receiving, usable and quarantined quantities, lots and expiry, role-controlled Stock Out requests, proof photos, adjustments, and grooming consumption. Stock deductions and reversals record movements. The Phase 3 notes record 48 passing tests, three skipped opt-in SQL Server tests, and verification of the inventory migration in SSMS. Those are historical phase results.

### Phase 4 — Customers and Pets

Authorized staff can add, find, and update customer and pet profiles and record the customer’s consent. The workflow supports return visits and multiple pets per owner. The Phase 4 notes record a clean Release build, 11 passing unit tests, and 52 passing integration tests at that checkpoint. You confirmed the phase and its migration.

### Phase 5 — Grooming Catalog and Pricing

Admins and Managers configure services, packages, eligibility rules, price rules, and supply estimates. Staff can create versioned price estimates, select optional add-ons, and record a reason when overriding a total. Estimates preserve the relevant price and package details across revisions. Approved shop prices and production catalog entries are operating inputs for this workflow.

### Phase 6 — Appointments and Grooming Visits

Staff can schedule visits, check in pets, associate signed waiver attachments and price-estimate versions, assign grooming work, print job orders or checklists, record actual supply use, and close visits through pickup and billing. The current checkout also has a walk-in board with existing-pet lookup, refresh, and waiting times. Permission-gated workspace search covers customers, pets, products, and retail sales. A single-screen registration flow for a brand-new walk-in and pet was not established in this review.

### Phase 7 — Home Grooming, Transport, and Deposits

The off-site workflow records home-service and transport requests, staff review, schedules, deposit requirements, and cancellation or refund review. The agreed planned service area was downtown Davao City, with transport assignment handled by the Manager. The 50% deposit discussed previously was a development/testing default. Confirm the production service area, deposit percentage, and refund process before treating them as shop policy.

### Phase 8 — Retail POS and Deposit Reconciliation

The Local POS records retail purchases, cash drawer activity, stock deductions and reversals, refunds, and deposit credits. It supports manually recorded online payments with a payment reference where applicable. A payment gateway with automatic GCash verification remains deferred. Reports can be exported as PDF. Full reconciliation and rollout still warrant acceptance using shop-approved settings.

## Current phase in detail

### Phase 9 — Customer Website and Shop Integration

- **Customer accounts.** Signed-in customers can open Overview, Profile, and Settings from My account. Profile supports name, email, and password changes. Changing an email or password requires the current password and a fresh sign-in. Settings saves a per-account reduced-motion preference and links to privacy and shop profile sharing. The latest customer Profile, Settings, and skeleton changes require no new migration.
- **Online grooming.** Customers can keep website pet profiles and request a preferred date. Staff receive the request through the shop inbox, confirm and schedule it, or cancel with a reason that is published back to the customer. A website account alone does not establish ownership of an existing walk-in record or its pets.
- **Catalog and pickup orders.** The website lists eligible retail products using usable stock published by SyncWorker. Pending pickup orders do not reserve stock. The shop rechecks price and stock at collection before recording the sale and deducting inventory. Declines and refunds flow back to the customer.
- **Consent and sync.** Customers can opt in to share their name, email, and optional mobile number with the shop. The worker skips matches with existing contact details for staff review. The staff header shows synchronization health, and local operations can continue offline.
- **Customer experience and privacy.** The site has contact information, terms, privacy and refund pages, cookie controls, a data deletion request mechanism, and a loading skeleton on slower navigation and while featured products load. The deletion process requires staff review. The skeleton respects reduced-motion preferences.

### Verification record and outstanding items

The Release solution build completed with zero warnings and errors. All 11 unit tests passed. The integration suite ran 122 cases, with 119 passed, zero failed, and three skipped. The three skipped tests require the dedicated `PawsNClawsPhase2RTests` LocalDB instance. Windows denied access to its registry configuration when checking and starting that instance.

In a later Windows run, the project owner started `PawsNClawsPhase2RTests` and ran the three SQL Server regression tests. The screenshots confirm a successful Release build and three passes with zero failures or skips. See [IT14 test plan and results](IT14-Test-Plan-and-Results.md) for the component and integration counts from the later QA pass.

The pickup integration test initially exposed a stylesheet cache regression. The MVC endpoints now generate the fingerprinted stylesheet URL. The pickup test passed on rerun, including the assertion for immutable static assets and the separate no-store assertion for HTML. The published build also returned the immutable cache header locally in Production mode. This verifies origin behavior. Verification at an edge CDN requires the live release URL.

The project owner confirmed database migrations and end-to-end shop workflow checks. The public website smoke check passed at 1280 px. The browser probe could not finish loading the home page at 390 px, so mobile and accessibility acceptance remain pending. The Windows working tree contains Phase 9 changes beyond the latest local commit. A fresh recovery drill and final release sign-off have not been recorded in this acceptance run.

### Phase 9 acceptance sequence

1. Confirm the intended QA databases and take backups. Verify Cloud migration history for `AddWebsiteGroomingRequestCancellation`, `AddWebsitePrivacyRequests`, and `AddShopProfileSharing`. Verify Local migration history for `AddWebsiteBookingCancellation` and `AddWebsiteSyncStatus`. Apply any pending migrations to the correct databases before starting the updated applications.
2. Run matching Website, Local, and SyncWorker builds. Sign in as a test customer. Exercise Profile, Settings, privacy controls, and email and password changes. Check the loading skeleton with a slow connection and with reduced motion enabled.
3. Submit one test grooming booking. Verify one inbox entry, confirmation and cancellation status round trips, and the customer-visible cancellation reason. Test consented contact import and confirm that existing walk-in contact matches remain available for staff review.
4. Submit and fulfill a test pickup order through an open cash drawer. Verify one sale, one stock deduction, the correct receipt and sync status, then verify the refund or reversal path. Stop and restart SyncWorker to check offline sales and recovery without duplicated records.
5. Run the full regression suite on the release candidate, including opted-in SQL Server checks where appropriate. Check CSS caching on the public release if a CDN is used. Complete a backup and restore drill, a mobile and accessibility review, and shop sign-off after the expected results are recorded.

## Rollout preparation

Matching Release publishes of the customer website, staff app, and SyncWorker were produced from the current Windows checkout of `Test_Customer_Web` on December 3, 2026, Philippine time. The checkout includes working-tree changes beyond commit `bbb2746`. The candidate is in `PawsNClaws.Web/bin/rollout-candidate-20261203-111550`. Each publish contains its executable assembly, dependency manifest, and runtime configuration. The website assets include the latest accessibility settings and order and sign-out confirmation flows. These website changes require no new migration.

The QA IIS folder exists. The rollout preparation session could not read the IIS site bindings or connect to the local SQL Server. The candidate has not been deployed. Record the intended production hosts and database pair, finish browser acceptance, and retain the previous application builds and verified backups for rollback before cutover.

## Additional workstreams

The staff dashboard and navigation shell, account and settings pages, payroll and Payslip/PDF workflows, technical backup and recovery, inventory alerts, PDF reporting, and optional SMS operations sit alongside the numbered roadmap. Their presence in the checkout does not establish that production configuration or operational acceptance is complete.

## Source notes

This status uses the original phase sequence from the project discussion, the Windows checkout on branch `Test_Customer_Web`, the repository notes for Phases 2R, 3, 4, 5, and 9, and the latest reported build and targeted test results. The [November 25 project specification](https://chatgpt.com/library?file_id=libfile_6364d36d1cec8191af1053bb48a4a0e3&account_id=personal) is the earlier requirements baseline. Later scope decisions and implementation evidence are reflected above.
