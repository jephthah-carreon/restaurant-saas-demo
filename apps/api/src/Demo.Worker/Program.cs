using Demo.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.AddDemoWorker();

builder.Build().Run();
