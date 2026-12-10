var builder = WebApplication.CreateBuilder(args);

// Register services (dependency injection container)
builder.Services.AddControllers();
builder.Services.AddOpenApi(); // generates the OpenAPI (Swagger) description of the API

var app = builder.Build();

// Configure the HTTP pipeline (middleware runs in this order for every request)
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // serves the API description at /openapi/v1.json
}

app.UseHttpsRedirection();
app.MapControllers();

app.Run();

// Makes Program visible to the integration-test project
public partial class Program { }
