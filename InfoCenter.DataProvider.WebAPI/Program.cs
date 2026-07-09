using InfoCenter.DataProvider;
var builder = WebApplication.CreateBuilder(args);

//builder.Services.AddDataProviderServices();

// Add services to the container.

builder.Services.AddControllers();


// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

Dictionary<string, string> options = new Dictionary<string, string>
{
    { "xmlPath", builder.Configuration["AppSettings:MockUpXmlPath"] }
};
builder.Services.AddDataProviderServices(
    builder.Configuration["AppSettings:RestService"], true,
    builder.Configuration["AppSettings:JsonSchemaPath"],
    builder.Configuration["AppSettings:YamlMailSchemaPath"],
    builder.Configuration["AppSettings:YamlMailTemplatePath"],
    builder.Configuration["AppSettings:DataContainerSchemaPath"],
    null);
//builder.Services.AddDataProviderServices(
//    builder.Configuration["AppSettings:MockUpXmlPath"],
//    builder.Configuration["AppSettings:MockUpXmlMetaDataPath"]);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
