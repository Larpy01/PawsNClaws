# Paws N’ Claws IT14 test plan and results

## Quality assurance and technical review

The review focused on payment and contact validation, pickup order submission, and the interfaces between the customer website, SyncWorker, and the staff POS. Quality control checks implementation results. Software quality assurance makes those checks repeatable, defines the evidence to retain, and records issues through resolution. Verification checks that the implementation follows specified rules. Validation checks that the delivered workflow supports the shop and customer tasks.

| Quality attribute | Expected behavior | Evidence |
| --- | --- | --- |
| Functional suitability | Pickup requires order review and records one collection and stock deduction | Website and POS integration tests |
| Reliability | Repeated sync and submission do not duplicate an order or sale | Pickup and booking replay assertions |
| Security | A customer cannot access or confirm another customer's pickup order | Website authorization and confirmation tests |
| Interaction capability | Customers can review, change, and confirm an order and complete the flow with a keyboard and assistive technology | Automated form checks and separate browser acceptance |
| Maintainability | The release builds and the same test commands run locally and in CI | Release build and xUnit reports |

The technical review traced form input through normalization, server-side checks, session state, and persistence. It identified a coverage gap around explicitly testing both sides of numeric limits and checking the cart contents after rejected requests. The new cases address that gap.

| SQA plan item | Project practice |
| --- | --- |
| Purpose and scope | Verify the current rollout candidate's business rules and Local, Web, and SyncWorker interfaces |
| Work products | User workflows, MVC code, database migrations, test cases, and release instructions |
| Standards and practices | Use the lecture’s product quality attributes, the repository’s MVC conventions, and the website accessibility criteria |
| Actions and timing | Review changed interfaces before testing, run component and regression tests on changes, and record acceptance before rollout |
| Tools and methods | xUnit, MVC test hosts, SQL Server LocalDB, GitHub Actions, and scripted acceptance tasks |
| Configuration management | Review changes through Git and tie test results to the build or commit actually tested |
| Records | Keep xUnit reports, a review issue log, and acceptance notes with their test environment |
| Roles | Developer runs verification. A review leader coordinates formal peer review. Shop representatives validate workflows and the product owner signs off. Peer review assignments and sign-off are pending. |

## Component and interface tests

| ID | Technique | Test data and expected result |
| --- | --- | --- |
| CT-01 | Equivalence partitioning and boundary value analysis | Mobile numbers of 10, 11, and 12 digits. Only 11 ASCII digits pass. Null, empty, letters, full-width digits, and a trailing newline are rejected. |
| CT-02 | Equivalence partitioning, boundary value analysis, and data flow | References of 5, 6, 29, 30, and 31 characters. The valid boundary values survive normalization. Separators, case, spaces, and invalid symbols exercise the validation and normalization steps. |
| CT-03 | Structural validation | Invalid product values fail before reaching storage. The existing tests use a database context with no provider to detect accidental persistence calls. |
| IT-01 | Boundary value analysis at the MVC interface | Submit pickup quantities 0, 1, 2, 98, 99, 100, and 1.5 with stock of 100. Only whole numbers from 1 to 99 appear in the cart after submission. |

### Control-flow review

- **InputFormats.Matches** has three short-circuit decisions, giving four paths under the decisions-plus-one convention. Null or empty skips validation. An overlength value stops before regex matching. Valid-length content can fail the regex or pass. CT-01 and CT-02 visit these outcomes through the public methods. No branch-coverage percentage is inferred from them.
- **CartController.Set** first checks model binding, product ID, and the submitted quantity range. It then computes the requested quantity, reads stock, and checks the combined quantity and product-count rules before saving the session. IT-01 exercises rejected numeric inputs and successful persistence with enough stock. It does not establish coverage of every independent path, including zero IDs and every multi-product limit.

## Integration sequence and smoke procedure

Use a mixed approach on the existing architecture. First verify input and service behavior from the bottom up. Then drive high-risk flows from the top down using the MVC test host. The xUnit HTTP clients drive MVC, and the test factories substitute isolated in-memory stores for Local and Cloud SQL Server. The cross-app cases use the real SyncWorker logic, run directly by the test harness. SQL Server constraints and migrations need a separate SQL Server run.

| Smoke step | Expected result |
| --- | --- |
| Open the website and public contact page | Pages load and business details and storefront hero are available |
| Sign in and save account settings | Account settings survive a new sign-in and are scoped to the account |
| Submit and process a grooming request | The request reaches staff once and can be scheduled without duplication |
| Open a cash drawer and submit a reviewed pickup order | A reviewed order reaches the shop and the order is visible only to its owner |
| Collect and reverse a pickup order | Stock, sale, and cash entries reconcile and repeating the action does not create duplicate records |

Full regression runs include representative business workflows, workflows likely affected by changes such as login and checkout, and the changed input boundaries. The GitHub workflow builds the solution, runs both suites on a Windows runner, and uploads xUnit XML evidence. A separate SQL Server step starts the dedicated LocalDB instance and requires all three SQL Server tests to pass with zero skips.

## Execution results

Run on December 3, 2026, Philippine time, against the current working tree with isolated test data.

| Check | Actual result |
| --- | --- |
| Release build | Passed with zero warnings and errors |
| Component tests | 30 passed, including 19 new contact and payment-reference cases |
| Website smoke and workflow tests | 16 passed, including 7 new cart boundary cases. These cases are included in the full regression count. |
| Full integration regression | 126 passed, 0 failed, 3 opt-in SQL Server tests skipped |
| Separate opted-in SQL Server run | All 3 cases stopped while opening LocalDB with runtime error 50. Test assertions were not reached. |
| SQL Server rerun on the developer's Windows account | After starting `PawsNClawsPhase2RTests`, the Release build completed with zero warnings or errors and all 3 SQL Server cases passed with zero failures or skips. Verified from the developer's screenshots on December 3, 2026, Philippine time. |

Local xUnit evidence is under `PawsNClaws.IntegrationTests/bin/IT14-20261203`.

## Acceptance and issue recording

For an observed alpha session, have a shop supervisor process a grooming request, a cashier collect and reverse a pickup order, and a customer review a pickup order using a phone and keyboard or screen reader. Record the scenario, expected and observed results, test account role, browser or assistive technology, severity, and retest result. For a beta session, invite selected staff and customers to use the integrated deployment in their usual environment and report failures. Both require participant feedback. A/B testing belongs to a specific research question with a defined success measure. This pass uses one release candidate.

| Issue | Evidence | Status |
| --- | --- | --- |
| SQL Server regression initially blocked in the Work session | The developer started the dedicated LocalDB instance and all three cases passed in a separate Windows run | Verified locally |
| Deployed usability and recovery are unverified | Manual mobile and screen-reader checks, the fresh backup/restore drill, and shop sign-off still need evidence | Open |
| GitHub-hosted CI run needs verification | Workflow now requires a passing SQL Server result | Pending first hosted run |

## QA deployment smoke checks

Record the release commit and artifact hash, the local and cloud migration IDs, the hosts tested, and the Philippine-time test timestamp with each run.

- Open the staff booking inbox, pickup inbox, and retail checkout as the assigned QA roles. Expect the required pages to load on the deployed build.
- Open the hosted customer account in a fresh anonymous session. Expect a sign-in redirect. On HTTPS, verify HSTS and that newly issued antiforgery cookies carry `Secure` and `HttpOnly`.
- Check for a successful sync heartbeat less than three minutes old. Use a uniquely marked synthetic booking and verify that exactly one inbox row appears. Cancel the test request and confirm its reason appears in the customer account.
- Record the expected result, observed result, and retest for each deviation. Capture live collection and refund outcomes only against an isolated QA cash drawer.

## Sources

- [Lecture 6 — Software Quality and Software Quality Assurance](https://chatgpt.com/library?file_id=libfile_3a1778285878819194041b35276f0d5f&account_id=personal)
- [Lecture 7 — Software Testing at the Component Level](https://chatgpt.com/library?file_id=libfile_556d27dea87c8191bb55bfa4811fd33d&account_id=personal)
- [Lecture 8 — Software Testing at the Integration Level](https://chatgpt.com/library?file_id=libfile_60aba38b65dc819181d861e42f215814&account_id=personal)
