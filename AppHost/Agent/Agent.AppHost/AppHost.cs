var builder = DistributedApplication.CreateBuilder(args);

// maf service
var mafApi = builder.AddProject<Projects.MafService_WebApi>("maf-api");
var mafWorker = builder.AddProject<Projects.MafService_Worker>("maf-worker")
    .WithReference(mafApi); 

builder.Build().Run();
