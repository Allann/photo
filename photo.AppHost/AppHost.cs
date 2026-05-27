var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .AddDatabase("photo");

builder.AddProject<Projects.photo_Api>("api")
    .WithReference(postgres)
    .WaitFor(postgres);

builder.Build().Run();
