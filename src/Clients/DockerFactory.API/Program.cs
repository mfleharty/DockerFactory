// The API runs on its own, next to the orchestrator. It is the home for
// factory stats once the orchestrator records its jobs somewhere both can read.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(); // /swagger

app.MapHealthChecks("/health"); // heartbeat

app.Run();
