// ERP suite playground: a small platform with every ERP module in it. Dev loop only: the WebApi loads each module, and its
// client parts, straight from the build output (Modules:Local and ClientModules:Local); there are no watchers, rebuild and
// restart to see a change.
//
//   postgres -> identity (5090)    tenant store + tenant databases + identity database, one server
//            \-> webapi (5080)  <-- blzwebclient (5070)
//
// Same ports as the modules' own playgrounds and the platform lab: stop those first. Data stays in the Docker volume
// "erp-suite-playground-data" and in .data (the module catalogs). Sign in on http://localhost:5070 as acme-admin@modular.local.

using System.Reflection;

var builder = DistributedApplication.CreateBuilder(args);

const int IdentityPort = 5090;
const int WebApiPort = 5080;
const int ClientPort = 5070;
const string Issuer = "http://localhost:5090/";
const string ClientOrigin = "http://localhost:5070";
const string ConnectorClientId = "organization-connector";
const string ConnectorSecret = "dev-organization-connector-secret";
const string SeedTenant = "hq";
const string DeploymentId = "suite";

// Name, module id, settings section (ApiBaseUrl: where the module reaches the gateway for MasterData and the others).
(string Name, string Id, string Section)[] modules =
[
    ("MasterData", "erp-masterdata", "MasterData"),
    ("Finance", "erp-finance", "Finance"),
    ("Inventory", "erp-inventory", "Inventory"),
    ("Purchasing", "erp-purchasing", "Purchasing"),
    ("Sales", "erp-sales", "Sales"),
    ("EInvoicing", "erp-einvoicing", "EInvoicing"),
    ("HR", "erp-hr", "HR"),
    ("Payroll", "erp-payroll", "Payroll"),
    ("CRM", "erp-crm", "Crm"),
    ("Reporting", "erp-reporting", "Reporting"),
    ("FixedAssets", "erp-fixedassets", "FixedAssets"),
    ("Expenses", "erp-expenses", "Expenses"),
    ("Budgeting", "erp-budgeting", "Budgeting"),
    ("Manufacturing", "erp-manufacturing", "Manufacturing"),
    ("Projects", "erp-projects", "Projects"),
    ("Consolidation", "erp-consolidation", "Consolidation"),
    ("Tax", "erp-tax", "Tax"),
];

var tenantData = builder.AddPostgres("tenant-data")
    .WithDataVolume("erp-suite-playground-data")
    .WithPgAdmin();
var tenantStore = tenantData.AddDatabase("TenantStore", databaseName: "PlaygroundTenants");
var identityDb = tenantData.AddDatabase("identity-db", databaseName: "identity");

var identity = builder.AddProject<Projects.WebApi_Identity_Server>("identity", launchProfileName: null)
    .WithHttpEndpoint(port: IdentityPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Identity__Issuer", Issuer)
    // Organization's connector calls its own central service with a client-credentials token: the identity service has one
    // configurable service client (Identity:ElsaClient), registered here as the connector. DEVELOPMENT ONLY secret.
    .WithEnvironment("Identity__ElsaClient__ClientId", ConnectorClientId)
    .WithEnvironment("Identity__ElsaClient__ClientSecret", ConnectorSecret)
    // A second tenant, made by an Organization tenant seed (see README, "Departments"), with its own admin.
    .WithEnvironment("Identity__Seed__Tenants__2__Id", SeedTenant)
    .WithEnvironment("Identity__Seed__Tenants__2__DisplayName", "Head office")
    .WithEnvironment("Identity__Seed__Users__3__Email", "hq-admin@modular.local")
    .WithEnvironment("Identity__Seed__Users__3__Password", "Dev-HqAdmin-2026!")
    .WithEnvironment("Identity__Seed__Users__3__DisplayName", "Hala HQ")
    .WithEnvironment("Identity__Seed__Users__3__Memberships__0__Tenant", SeedTenant)
    .WithEnvironment("Identity__Seed__Users__3__Memberships__0__Role", "tenant-admin")
    .WithReference(identityDb, connectionName: "identity").WaitFor(identityDb)
    .WithHttpHealthCheck("/health");

var data = Metadata("PlaygroundData");
var workspace = Metadata("Workspace");
var configuration = Metadata("Configuration");
var catalog = Path.Combine(data, "modules");
var clientCatalog = Path.Combine(data, "client-modules");

var webApi = builder.AddProject<Projects.WebApi>("webapi", launchProfileName: null)
    .WithHttpEndpoint(port: WebApiPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Modules__Pool", "playground")
    .WithEnvironment("Modules__Role", "Api")
    .WithEnvironment("Modules__Path", catalog)
    .WithEnvironment("Modules__Settings__client-modules__ClientModules__Path", clientCatalog)
    .WithReference(tenantStore).WaitFor(tenantStore)
    .WithEnvironment("DatabaseServers__TenantStore__Provider", "PostgreSql")
    .WithReference(tenantData)
    .WithEnvironment("DatabaseServers__tenant-data__Provider", "PostgreSql")
    .WithEnvironment("Auth__Authority", Issuer)
    .WithEnvironment("Auth__Audience", "modular-webapi")
    .WithEnvironment("Cors__AllowedOrigins__0", ClientOrigin)
    .WithEnvironment("Access__DevGrants__0__Tenant", "acme")
    .WithEnvironment("Access__DevGrants__0__Email", "acme-admin@modular.local")
    // A second person, to approve what the admin wrote (a document is approved by someone other than its writer).
    .WithEnvironment("Access__DevGrants__1__Tenant", "acme")
    .WithEnvironment("Access__DevGrants__1__Email", "editor@modular.local")
    .WithEnvironment("Access__DevGrants__1__Permissions__0", "erp-finance.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__1", "erp-masterdata.read")
    .WithEnvironment("Access__DevGrants__1__Permissions__2", "erp-payroll.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__3", "erp-hr.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__4", "erp-reporting.read")
    .WithEnvironment("Access__DevGrants__1__Permissions__5", "erp-fixedassets.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__6", "erp-expenses.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__7", "erp-budgeting.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__8", "erp-manufacturing.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__9", "erp-projects.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__10", "erp-consolidation.*")
    .WithEnvironment("Access__DevGrants__1__Permissions__11", "erp-tax.*")
    // Organization: central service and its own connector in this one WebApi (as the Organization playground's "central"
    // deployment). The deployment id is what a tenant seed names; the seeds are pulled every few seconds.
    .WithEnvironment("Platform__DeploymentId", DeploymentId)
    .WithEnvironment("Tenancy__Seeds__Interval", "00:00:15")
    .WithEnvironment("Modules__Settings__organization__Organization__Mode", "Central")
    .WithEnvironment("Modules__Settings__organization__Organization__TrustedIssuers", Issuer)
    .WithEnvironment("Modules__Settings__organization__Organization__ServiceClients", ConnectorClientId)
    .WithEnvironment("Modules__Settings__organization__Organization__CentralUrl", "http://localhost:" + WebApiPort.ToString() + "/api/organization/")
    .WithEnvironment("Modules__Settings__organization__Organization__TokenEndpoint", Issuer + "connect/token")
    .WithEnvironment("Modules__Settings__organization__Organization__ClientId", ConnectorClientId)
    .WithEnvironment("Modules__Settings__organization__Organization__ClientScope", "api")
    .WithEnvironment("Modules__Settings__organization__Organization__ClientSecret", ConnectorSecret)
    .WithEnvironment("Modules__Settings__organization__Organization__PollInterval", "00:00:05")
    .WithEnvironment("Modules__Local__organization", OrgBuilt("src", "WebApi.Modules.Organization.Web"))
    .WithEnvironment("Modules__Settings__client-modules__ClientModules__Local__WebApi.Modules.Organization.Client", OrgBuilt("src", "WebApi.Modules.Organization.Client") + "soft.square.net.WebApi.Modules.Organization.Client.dll")
    .WithEnvironment("Modules__Settings__client-modules__ClientModules__Local__Module.Organization", OrgBuilt("src", "Module.Organization") + "soft.square.net.Module.Organization.dll")
    // The seed tenant's admin: every ERP permission there too (Organization's own permissions come from the seed's position).
    .WithEnvironment("Access__DevGrants__2__Tenant", SeedTenant)
    .WithEnvironment("Access__DevGrants__2__Email", "hq-admin@modular.local")
    .WaitFor(identity)
    .WithHttpHealthCheck("/health");

const string ClientLocal = "Modules__Settings__client-modules__ClientModules__Local__";
for (var i = 0; i < modules.Length; i++)
{
    var (name, id, section) = modules[i];
    var project = $"ModularBlazor.Module.ERP.{name}";
    string Built(string layer) => Path.Combine(workspace, project, "src", $"{project}.{layer}", "bin", configuration, "net10.0") + Path.DirectorySeparatorChar;

    // Every permission of the module for the dev admin of tenant acme.
    webApi.WithEnvironment($"Access__DevGrants__0__Permissions__{i}", $"{id}.*");
    webApi.WithEnvironment($"Access__DevGrants__2__Permissions__{i}", $"{id}.*");
    webApi.WithEnvironment($"Modules__Settings__{id}__{section}__ApiBaseUrl", "http://localhost:" + WebApiPort.ToString());
    webApi.WithEnvironment($"Modules__Local__{id}", Built("Web"))
        .WithEnvironment(ClientLocal + $"{project}.Client", Built("Client") + $"{project}.Client.dll")
        .WithEnvironment(ClientLocal + $"{project}.Admin", Built("Admin") + $"{project}.Admin.dll");
}

string OrgBuilt(string folder, string project) =>
    Path.Combine(workspace, "Module.Organization", folder, project, "bin", configuration, "net10.0") + Path.DirectorySeparatorChar;

builder.AddProject<Projects.ModularBlazor_BlzWebClient>("blzwebclient", launchProfileName: null)
    .WithHttpEndpoint(port: ClientPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WaitFor(identity)
    .WaitFor(webApi);

builder.Build().Run();

static string Metadata(string key) =>
    Assembly.GetEntryAssembly()!.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value!;
