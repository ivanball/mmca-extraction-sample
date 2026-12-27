# From one application to services, in four steps

This repository takes a small .NET application and moves one of its modules into a service of its own.
Each step is one commit with a tag, so you can read exactly what the move costs.

It tests one claim of the [MMCA.Common](https://www.nuget.org/packages?q=MMCA.Common) framework:

> When a module leaves the monolith, its Domain, Application, Shared, Infrastructure and API code does
> not change. Only host wiring and transport are added.

For the module moved here, the claim holds. A script checks it, and you can run it yourself:

```bash
pwsh build/check-module-unchanged.ps1 -Ref 4-own-database
```

It compares every file under `Source/Modules/Orders` with the same folder at the first tag. It exits
with 1 and lists the files if any was changed, added or removed.

## The application

A support desk with three modules:

- **Orders**: people open orders. This is the module that moves.
- **Identity**: accounts and sign-in. It moves too: once there are several hosts, one of them has to sign
  the tokens that the others check.
- **Billing**: opens an invoice for each new order. It stays where it was.

Orders does not call Billing. It publishes an event, "an order was opened", and Billing listens. In the
monolith that event stays inside one process. After the split it crosses a message broker. The code that
publishes it and the code that handles it are the same files in both cases.

## The four steps

| Tag | What it adds |
| --- | --- |
| `1-monolith` | The starting point: all three modules in one host |
| `2-service-host` | A host for Orders and a host for Identity. They are built and tested, but nothing uses them yet |
| `3-gateway` | A reverse proxy (YARP) with its route table in `appsettings.json`, so clients keep one address. Nothing uses it yet |
| `4-own-database` | The switch: a database per host, RabbitMQ between them, and the old host reduced to Billing |

Start with the whole change, then read it step by step:

```bash
git diff 1-monolith 4-own-database --stat

git diff 1-monolith 2-service-host
git diff 2-service-host 3-gateway
git diff 3-gateway 4-own-database
```

`Source/Modules` does not appear in any of them. What you will see instead:

- **New**: `Source/Services` (the two service hosts), `Source/Hosts/Contoso.Support.Gateway`, and tests.
- **Changed**: the old host (`Source/Hosts/Contoso.Support.Web`), the project that starts everything
  (`Source/Hosting/Contoso.Support.AppHost`), one address in the UI host, and the architecture tests that
  named the old host. The end-to-end tests moved, and now go through the gateway.
- **One database migration each for Identity and Billing.** Each now has a database to itself, and the
  framework keeps its table of scheduled jobs in a host's main database. The migration adds that table.
  It is in the migrations projects under `Source/Hosting`, not in the modules.

After step 4 the application looks like this:

```text
browser -> ui -> gateway -> identity -> Support_Identity
                         -> orders   -> Support_Orders (and one more database for the tenant "globex")
                         -> web      -> Support_Billing

orders -> RabbitMQ -> web    "an order was opened"
```

## Run it

You need the .NET 10 SDK and Docker.

**See the split work, with one command:**

```bash
dotnet test --solution Contoso.Support.Integration.slnx
```

This starts SQL Server and RabbitMQ in containers and the four hosts as separate processes. It signs in
through the gateway, places an order through the gateway, and waits until Billing, in another process, has
opened the invoice. It removes everything when it is done.

**Click through it:**

```bash
dotnet run --project Source/Hosting/Contoso.Support.AppHost
```

CI builds this project and does not run it; the command above is the tested one. Run this in a normal
terminal, not in a background job. It opens a dashboard that lists every process.
Open `ui`. Sign in as `admin@acme.example` with the password in the dashboard's
`first-administrator-password` parameter, or register an account. The gateway uses the .NET development
certificate, so run `dotnet dev-certs https --trust` once if you never did.

**Build and run the fast tests, without Docker:**

```bash
dotnet build Contoso.Support.slnx
dotnet test --solution Contoso.Support.slnx
```

## What the split costs

The module's code did not change. The system around it did, and that is not free:

- **More to run.** Two application processes became five. There is a broker to operate, and each host has
  its own database to back up and upgrade.
- **The invoice arrives later.** Billing hears about an order after the order is saved. For a moment there
  is an order without an invoice.
- **A message can arrive twice.** The handler looks for an existing invoice first, and each host remembers
  the messages it has handled.
- **No query across modules.** Orders and invoices are in different databases, so SQL cannot join them.
- **More shared settings.** The hosts must agree on the token audience, the event namespace and the key
  that signs messages. The gateway and the UI share one more secret.
- **More hops.** Every request passes the gateway first.
- **Two admin features moved with Orders.** Webhook management and the change history are controllers in
  the Orders module. The change history now covers Orders only: Billing still records its changes, but no
  address serves them.

Split when a module needs its own release schedule, its own scale or its own team. If none of those is
true, stop at `1-monolith`.

## What this sample leaves out

- **Moving existing data.** Every database here starts empty. A real system has to copy the module's rows
  into the new database and switch over.
- **Deployment.** The generated Azure recipe describes the monolith, so the last commit removed it. You can
  still see it at the tags.
- **Direct calls between services.** Nothing here needs one. The framework supports gRPC for that.

## How it was made

The starting point is the output of the public templates, plus the event handler in Billing with its test
and one line that allows it to know the Orders event:

```bash
dotnet new install MMCA.Templates@1.109.0
dotnet new mmca-app -n Contoso.Support --module Orders --aggregate Order --sign-in --integration-tests
pwsh build/add-module.ps1 -Name Billing -Aggregate Invoice
```

It is built on **MMCA.Common 1.358.0**. The steps follow Phase 8 of the
[Building by Hand](https://ivanball.github.io/docs/guides/common-BUILD-BY-HAND.html) guide.

## License

[Apache-2.0](LICENSE)
