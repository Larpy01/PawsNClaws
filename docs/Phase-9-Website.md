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

Website sign-in remains separate from the shop’s customer records. Staff verify the customer before linking a scheduled visit. Payments are taken at pickup.

## Customer profile sync and workspace defaults

- Apply `AddShopProfileSharing` to the cloud database and `AddWebsiteSyncStatus` to the shop database before deploying the updated website, local app, and SyncWorker.
- Customers can share their shop profile at registration or under **My account → Your personal data**. The next successful cycle imports their name, email, and optional mobile number into **Customers & Pets**. Email or phone matches with other shop records are skipped for staff review. Sync never merges existing walk-in records or copies passwords or pet profiles. A phone can be added to an already imported record if its phone is still blank.
- The workspace header displays the health of website synchronization. It shows offline after a failed cycle or three minutes without a successful report. The local POS can continue operating while website sync is offline.
- Under **Settings → Workspace preferences**, select a theme, contrast, and desktop sidebar layout, then choose **Save workspace defaults**. Saved settings follow the staff account on sign-in. Preview changes and ordinary sidebar toggles apply only to the current session.

## Release checklist

- Take backups and review the idempotent scripts before running them against the intended databases. Confirm `AddWebsiteBookingCancellation` is in the local migration history and `AddWebsiteGroomingRequestCancellation` is in the cloud migration history.
- Release the matching builds of the local app, website, and SyncWorker. Stop the old worker before starting the updated worker against the same database pair. Check the worker log after its initial cycle for sync warnings.
- In the local app, check **Inventory → Stock → Website catalog**. **Enabled** means the product qualifies for publication on the next successful sync. For an active retail product such as bottled pet shampoo, open **Edit inventory settings** and select **Eligible for the online catalog**. Retail products must be sold by **Each**. Grooming supplies tracked by volume need a separate retail SKU to be sold as bottles.
- After sync, check the website listing against **Usable** stock in Inventory. Only whole units from nonexpired stock outside quarantine count. Out-of-stock products remain visible with **Add to cart** disabled. The order limit is 99 units per product even when more are available. Pickup orders do not reserve stock.
- Check a grooming request from submission through confirmation or cancellation. **Cancel request** requires a reason and closes the request. If it has a scheduled appointment, it also releases the slot unless the visit has started. The customer sees the reason under **My account → Grooming requests** after sync.
- For offline recovery, stop only SyncWorker. Keep both apps available and complete one local cash sale. Submit one website grooming request and confirm it remains pending while the worker is stopped. Restart the worker and check for one local request, updated online availability, and the original sale and cash entry. Restart the worker again and verify the same records appear only once.

## Privacy and consumer protection release checks

1. Verify the business details in `PawsNClaws.Web/appsettings.json`. The public footer and contact page use those defaults. To override them, set the website process environment variables below and restart it. Set the staff app's privacy contact and retention notice as well.

   | Setting | What to enter |
   | --- | --- |
   | `Business__RegisteredName` | Registered business name |
   | `Business__Address` | Full physical shop address |
   | `Business__Phone` | Business landline or mobile number |
   | `Business__Email` | Monitored consumer support email |
   | `Privacy__ContactEmail` | Monitored privacy-request email |
   | `Privacy__RetentionNotice` | Approved retention periods or criteria for account, order, booking, and backup records |

2. Apply the cloud migration `AddWebsitePrivacyRequests` before starting the new website. When the terms change, update the policy and its version together. New customers must confirm they are 18 or older and accept the version shown. The website does not collect a birth date or copy of an ID for this. A parent or guardian can use their own account. Existing accounts have no historical acceptance entry.
3. Assign a privacy contact to review the deletion queue in the cloud database regularly. The customer's authenticated request records the first submission date. The query below lets an authorized operator find requests without listing contact or transaction details in the queue output. Keep access limited and handle corrections, deletion or blocking, statutory retention, and the customer response through the shop's privacy process. Check linked website and shop copies, inboxes, and backups. Record the disposition and any retention reason in the shop's restricted request log. There is no automatic purge.

   ```sql
   SELECT Id, DataDeletionRequestedAtUtc
   FROM dbo.Customers
   WHERE DataDeletionRequestedAtUtc IS NOT NULL
   ORDER BY DataDeletionRequestedAtUtc, Id;
   ```

4. Verify the policy links, required age and terms confirmations, and an authenticated deletion request against the intended test database. Check that the cookie notice can be dismissed and restored from the cookie policy and that the cart works either way. Tab through all public forms and the skip link at desktop and mobile widths. Use a screen reader to check field errors, form labels, headings, and checkout totals.
5. Compare a test pickup order's cart total with its receipt, including any applicable tax. Discuss grooming estimates and any optional fees before the customer agrees. Keep product and service descriptions factual. Publish reviews only with a process for verifying authenticity and disclosing incentives, if reviews are ever added.
6. The homepage uses the existing golden retriever WebP. Keep a record of creator, source, license or permission, and required attribution for the hero and any stock images before public release. Give meaningful images descriptive alt text and use empty alt text or hide purely decorative artwork from assistive technology.

### Third-party data flow review

Run `./scripts/Test-NuGetVulnerabilities.ps1` from the repository root in PowerShell to scan the restored solution for known advisories, including transitive packages. It requires access to the configured advisory sources and reports findings without installing or updating packages.

| Component | Observed use |
| --- | --- |
| Public website | ASP.NET Core Identity, antiforgery, cart sessions, and short-lived status messages use first-party cookies. The storefront uses native form controls and server validation. No advertising, analytics, remote font, review, or marketing SDK was found in the public layout. |
| Local staff app | Bootstrap, jQuery, and validation assets are served locally where referenced. PDFsharp and SkiaSharp are server-side document and image libraries. |
| SyncWorker and hosting | The worker exchanges booking and pickup records and publishes the catalog using the configured shop and website SQL databases. Verify deployment-level logs, and the hosting provider's processing terms before release. |

The current app has no marketing subscription to unsubscribe from. If promotional messaging is introduced, add a separate unchecked opt-in, record the choice, and provide a working unsubscribe path before sending marketing.

References for this review include the [Data Privacy Act and NPC guidance](https://privacy.gov.ph/data-privacy-act/), [NPC erasure guidance](https://privacy.gov.ph/right-to-erasure-or-blocking/), [Internet Transactions Act](https://elibrary.judiciary.gov.ph/thebookshelf/showdocs/2/96902), [DTI guidance on returns](https://fairtrade.dti.gov.ph/faq/is-no-return-no-exchange-policy-allowed/), [IPOPHL photography guidance](https://www.ipophil.gov.ph/news/ipophl-answers-faqs-on-photography-and-copyright/), and [WCAG 2.2](https://www.w3.org/TR/WCAG22/).

## Booking push notifications

OneSignal delivers opt-in website booking confirmations and cancellations. Paws N’ Claws records the booking status in the customer account before its worker attempts delivery. Booking details stay in the account. The notification contains a generic message and opens the account over HTTPS.

1. Create a separate web-only OneSignal app for each QA and production storefront origin. Configure its exact HTTPS origin and the service worker supplied by the storefront. Enable Token Identity Verification in OneSignal. Keep localhost tests on port 7000 and use a test provider response for local automated tests.
2. Apply the cloud migration for booking push before enabling the feature. Configure the storefront with `OneSignal__Enabled`, `OneSignal__AppId`, and `OneSignal__IdentityVerificationKey`. Store the ES256 private key in the hosting secret store. Configure the sync worker with `OneSignal__Enabled`, the same `OneSignal__AppId`, `OneSignal__ApiKey`, and `OneSignal__PortalUrl` pointing to the HTTPS customer account, such as `https://shop.example/Account`. The API key belongs only on the worker.
3. In QA, sign in as a synthetic customer, opt in on a supported browser and confirm a booking. Check the customer-visible confirmation and the notification, then cancel the booking and check the same flow. Replay the sync cycle and check for duplicates. Verify permission denial, opt-out, sign-out and account switching on a shared browser.
4. To pause enrollment and delivery, turn off `OneSignal__Enabled` on both hosts. Keep the cloud migration applied so compatible builds can still read and write the same schema. Let existing notices expire before re-enabling an environment after a long interruption.

[OneSignal Web Push setup](https://documentation.onesignal.com/docs/en/web-push-setup) · [Token Identity Verification](https://documentation.onesignal.com/docs/en/identity-verification) · [Idempotent API requests](https://documentation.onesignal.com/reference/idempotent-notification-requests)
## Storefront cache and CDN

- The homepage requests featured products as the section approaches the viewport. The website holds featured products and the first three unfiltered Shop pages in memory for 15 seconds per website process. Search, cart edits, and checkout read current data from the website database. Website stock is the latest snapshot published by SyncWorker. The local POS checks shop inventory again at collection.
- Inventory loads the selected tab from the staff host. Stock balances use one query for product metadata, on-hand stock, and batch totals. The staff host serves its own assets so it remains usable offline. Downloadable evidence stays on the authenticated staff host and retains its original bytes and integrity hash.
- Keep approved future photos in an optimized format such as WebP, provide intrinsic dimensions and descriptive alt text for informative images, and add native lazy loading to images below the first screen.

To enable the CDN on the public release, publish the Release build to the website's HTTPS origin, then proxy its production DNS record in the CDN account. For Cloudflare, use **Cache Rules** to allow caching only on that hostname for the public stylesheet, favicon, homepage photo, and featured-products script paths, including their fingerprinted variants. Respect origin cache headers and include the query string in the cache key. Keep HTML, authentication, forms, carts, and private uploads out of the CDN cache.

After enabling the proxy, request the versioned CSS twice and check for a cache hit on the second request. Verify that an account or cart response returns `Cache-Control: no-store` and bypasses the edge cache. See [Cloudflare Cache](https://developers.cloudflare.com/cache/get-started/) and [ASP.NET Core static assets](https://learn.microsoft.com/aspnet/core/fundamentals/static-files?view=aspnetcore-10.0).
