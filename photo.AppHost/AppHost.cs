using photo.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithPgAdmin()
    .AddDatabase("photo");

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator();

var blobs = storage.AddBlobs("blobs");

var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithEnvironment("KEYCLOAK_ADMIN", "admin")
    .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", "admin");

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
    .WithEnvironment("KeycloakAdmin__AdminUsername", "admin")
    .WithEnvironment("KeycloakAdmin__AdminPassword", "admin")
    .WaitFor(postgres)
    .WaitFor(keycloak)
    .WithSwagger()
    .WithReDoc()
    .WithScalar();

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
builder.AddNextJsApp("web", "../photo.Web", "dev")
    .WithHttpEndpoint(port: 3000, name: "http")
    .WithExternalHttpEndpoints()
    .WithNpm()
    .WithEnvironment("NEXT_PUBLIC_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WithEnvironment("NEXT_PUBLIC_BLOB_URL", "http://127.0.0.1:10000/devstoreaccount1/photos")
    .WithEnvironment("AUTH_KEYCLOAK_ID", "photo-web")
    .WithEnvironment("AUTH_KEYCLOAK_ISSUER", ReferenceExpression.Create(
        $"{keycloakHttp}/realms/photo"))
    .WaitFor(api)
    .WaitFor(keycloak);

builder.Build().Run();
