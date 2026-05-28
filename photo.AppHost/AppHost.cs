var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .AddDatabase("photo");

var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithEnvironment("KEYCLOAK_ADMIN", "admin")
    .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", "admin");

builder.AddProject<Projects.photo_Api>("api")
    .WithReference(postgres)
    .WithReference(keycloak)
    .WithEnvironment("Keycloak__realm", "photo")
    .WithEnvironment("Keycloak__auth-server-url", "http://localhost:8080")
    .WithEnvironment("Keycloak__ssl-required", "none")
    .WithEnvironment("Keycloak__resource", "photo-frontend")
    .WithEnvironment("Keycloak__verify-token-audience", "false")
    .WithEnvironment("KeycloakAdmin__BaseUrl", "http://localhost:8080")
    .WithEnvironment("KeycloakAdmin__Realm", "photo")
    .WithEnvironment("KeycloakAdmin__AdminUsername", "admin")
    .WithEnvironment("KeycloakAdmin__AdminPassword", "admin")
    .WaitFor(postgres)
    .WaitFor(keycloak);

builder.Build().Run();
