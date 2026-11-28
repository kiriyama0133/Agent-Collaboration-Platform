var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL server & MafService dedicated database (injected as ConnectionStrings:DefaultConnection)
var postgres = builder.AddPostgres("postgres").WithImageTag("18")
    .WithDataVolume("maf-postgres-data")
    .WithPgAdmin();
var mafDb = postgres.AddDatabase("DefaultConnection", "MafService");

// RabbitMQ broker for MassTransit cross-process events & Saga
var rabbitmq = builder.AddRabbitMQ("rabbitmq")
    .WithManagementPlugin();

// maf service
var mafApi = builder.AddProject<Projects.MafService_WebApi>("maf-api")
    .WithReference(mafDb)
    .WithReference(rabbitmq)
    .WaitFor(mafDb)
    .WaitFor(rabbitmq);

var mafWorker = builder.AddProject<Projects.MafService_Worker>("maf-worker")
    .WithReference(mafApi)
    .WithReference(mafDb)
    .WithReference(rabbitmq)
    .WaitFor(mafDb)
    .WaitFor(rabbitmq);

// Microsoft Agent Framework DevUI (Razor Pages + MapDevUI)
var devUi = builder.AddProject<Projects.DevUI>("devui")
    .WithReference(mafApi)
    .WaitFor(mafApi)
    .WithExternalHttpEndpoints();

builder.Build().Run();
