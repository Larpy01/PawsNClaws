# Phase 9 website and shop integration

Customers can register, sign in, manage private pet profiles, request in-shop grooming, and place pay-at-pickup orders. Each grooming request records a preferred date. An Admin or Manager opens **Front desk → Online grooming requests → Process request**, verifies the customer, and prepares the local pet profile if needed with the customer's consent. They can create or select a price estimate and then schedule and confirm the request. If a matching appointment already exists, they can link it instead. The next sync publishes the confirmation or a subsequent cancellation.

The worker publishes active, sellable products marked visible online and counts usable stock that has not expired. Online quantities can lag the POS. The cart checks the latest published quantity, but an order does not reserve stock or take payment. The website displays **Received by shop** once the worker has saved the local inbox copy.

Staff open **Sales → Pickup orders** and take cash when a customer collects an order. The POS validates the quoted prices and current stock, then records the sale, cash drawer movement, and stock deduction together. A changed price or insufficient stock blocks collection. Staff can decline a pending order with a customer-visible reason. The existing POS refund reverses the original stock and cash movements, and the worker publishes the resulting statuses to the customer. Operational writes stay local when the internet is unavailable.

## QA setup

1. Configure `ConnectionStrings__CloudConnection` for the website and the worker through the host environment or local development secrets. Give the worker its separate `ConnectionStrings__LocalConnection` for the shop database. Use the matching QA databases for both apps. Run one sync worker for that database pair.
2. Apply the cloud migrations with `CloudDbContext` and the local migrations with `LocalDbContext`. From the repository root, build in Release and use the migration scripts below to review the SQL before running it against each QA database.
3. Start `PawsNClaws.Web`, `PawsNClaws.Local`, and `PawsNClaws.SyncWorker`. The worker runs a cycle on startup and then approximately once a minute.
4. Register a QA customer, add a pet, and send a grooming request. Verify the request appears once in the staff inbox. Process it as a Manager. Prepare a local profile, create a price estimate using a configured price rule, choose a groomer and time, and schedule and confirm the request. Verify the date on the public account page. Cancel it and verify the cancellation syncs.
5. Make an in-stock QA product visible online, add it to a cart, and place a pickup order. Verify placing the order leaves stock unchanged. Collect it through an open cash drawer, retry the same submission, and verify a single sale and stock deduction. Refund it and check the reversal and website status. Turn visibility off and confirm the product disappears after sync.

```powershell
dotnet ef migrations script --idempotent --context CloudDbContext --project .\PawsNClaws.Infastructure --startup-project .\PawsNClaws.Web --configuration Release --output "$env:TEMP\PawsNClaws-Phase9-Cloud.sql" -- --environment Development
dotnet ef migrations script --idempotent --context LocalDbContext --project .\PawsNClaws.Infastructure --startup-project .\PawsNClaws.Local --configuration Release --output "$env:TEMP\PawsNClaws-Phase9-Local.sql"
```

Website accounts remain separate from existing walk-in records. Staff verify the customer before linking a scheduled visit. Payments are taken at pickup.
