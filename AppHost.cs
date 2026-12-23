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
    webApi.WithEnvironment($"Modules__Settings__{id}__{section}__ApiBaseUrl", "http://localhost:" + WebApiPort.ToString());
    webApi.WithEnvironment($"Modules__Local__{id}", Built("Web"))
        .WithEnvironment(ClientLocal + $"{project}.Client", Built("Client") + $"{project}.Client.dll")
        .WithEnvironment(ClientLocal + $"{project}.Admin", Built("Admin") + $"{project}.Admin.dll");
}

builder.AddProject<Projects.ModularBlazor_BlzWebClient>("blzwebclient", launchProfileName: null)
    .WithHttpEndpoint(port: ClientPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WaitFor(identity)
    .WaitFor(webApi);

builder.Build().Run();

static string Metadata(string key) =>
    Assembly.GetEntryAssembly()!.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value!;
