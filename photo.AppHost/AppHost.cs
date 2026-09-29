using photo.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithPgAdmin()
    .WithDataVolume()
    .AddDatabase("photo");

// The emulator needs its own data volume: without one, every AppHost restart starts Azurite empty while
// Postgres (which has a volume) keeps the Versions pointing at the images, so every image breaks.
var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(emulator => emulator.WithDataVolume());

var blobs = storage.AddBlobs("blobs");

// Admin credentials come from parameters (values in appsettings.json / user
// secrets) per the Aspire Keycloak integration docs, and the photo realm —
// clients, roles, disabled default required actions — is seeded on container
// start from Realms/photo-realm.json.
//
// VERIFY_PROFILE must stay disabled in the realm: members have no lastName
// (alias-only identity), and modern Keycloak otherwise rejects logins with
// "Account is not fully set up". Realm edits only re-import onto an EMPTY
// data volume — delete the keycloak volume to apply changes to the JSON.
var keycloakAdminUsername = builder.AddParameter("keycloak-admin-username");
var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", secret: true);

var keycloak = builder.AddKeycloak("keycloak", 8080, keycloakAdminUsername, keycloakAdminPassword)
    .WithDataVolume()
    .WithRealmImport("./Realms");

var keycloakHttp = keycloak.GetEndpoint("http");

var api = builder.AddProject<Projects.photo_Api>("api")
    .WithReference(postgres)
    .WithReference(keycloak)
    .WithReference(blobs)
    .WithEnvironment("Keycloak__realm", "photo")
    .WithEnvironment("Keycloak__auth-server-url", keycloakHttp)
    .WithEnvironment("Keycloak__ssl-required", "none")
    .WithEnvironment("Keycloak__resource", "photo-frontend")
    .WithEnvironment("Keycloak__verify-token-audience", "false")
    .WithEnvironment("KeycloakAdmin__BaseUrl", keycloakHttp)
    .WithEnvironment("KeycloakAdmin__Realm", "photo")
    .WithEnvironment("KeycloakAdmin__AdminUsername", keycloakAdminUsername)
    .WithEnvironment("KeycloakAdmin__AdminPassword", keycloakAdminPassword)
    // Seeds sample Members, Groups and Works into an empty database (see DevSeeder; password P@ssword1!).
    .WithEnvironment("DevSeed__Enabled", "true")
    .WaitFor(postgres)
    .WaitFor(keycloak)
    .WithSwagger()
    .WithReDoc()
    .WithScalar();

// Talovyn Desktop is the personal-library entry point into Talovyn Community. It is
// an Avalonia executable, so it is hosted as an executable resource rather than
// an ASP.NET Core project resource.
builder.AddExecutable("desktop", "dotnet", "../Photo.Desktop", "run")
    // Where "Sign in to Community" and Share go (the photo-desktop client in the realm).
    .WithEnvironment("TALOVYN_COMMUNITY_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("TALOVYN_COMMUNITY_ISSUER", ReferenceExpression.Create($"{keycloakHttp}/realms/photo"));

// ─── Next.js web frontend ────────────────────────────────────────────────────
// Aspire.Hosting.JavaScript runs `npm run dev` inside photo.Web/ and wires
// environment variables so the Next.js app can reach the API and Keycloak.
//
// Hot reload: Next.js Fast Refresh handles frontend file changes automatically;
// restarting the AppHost is only needed when orchestration changes (new services, etc.).
//
// AUTH_SECRET and AUTH_KEYCLOAK_SECRET must be set in user secrets or .env.local:
//   photo.Web/.env.local  ←  copy from photo.Web/.env.local.example and fill in secrets
//
// The dev script uses `next dev --webpack`: Turbopack (the Next 16 default)
// triggers a kernel-driver BSOD (0x3B) on this dev machine.
builder.AddNextJsApp("web", "../photo.Web", "dev")
    // Not proxied: Next listens on :3000 itself, so Auth.js sees the host the browser actually used
    // (localhost:3000 or web-photo.dev.localhost:3000) and the Keycloak redirect_uri returns to that
    // same host, where the PKCE/state cookies live. Behind Aspire's proxy Auth.js saw a random
    // internal port; pinning AUTH_URL to one host broke sign-in started from the other.
    .WithHttpEndpoint(port: 3000, name: "http", isProxied: false)
    .WithExternalHttpEndpoints()
    .WithNpm()
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WithEnvironment("AUTH_KEYCLOAK_ID", "photo-web")
    .WithEnvironment("AUTH_KEYCLOAK_ISSUER", ReferenceExpression.Create(
        $"{keycloakHttp}/realms/photo"))
    .WaitFor(api)
    .WaitFor(keycloak);

builder.Build().Run();
