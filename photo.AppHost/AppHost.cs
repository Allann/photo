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

builder.AddProject<Projects.photo_Api>("api")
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

builder.Build().Run();
