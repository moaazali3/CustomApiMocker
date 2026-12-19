using Microsoft.Extensions.Options;
using MochApi.Nightwatcher;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddSingleton<GatemanMockService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<NightwatcherAuthService>();

builder.Services.AddOpenApi();
builder.Services.AddMemoryCache();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(options =>

{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });

    // Used only by NightwatcherController (hidden Gateman mock); existing endpoints keep "AllowAll".
    options.AddPolicy("Nightwatcher", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
}

);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
   
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("AllowAll"); 
app.UseDefaultFiles();   
app.UseStaticFiles();   
app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

// Exposed so the xUnit test project can host the app with WebApplicationFactory<Program>.
public partial class Program { }
