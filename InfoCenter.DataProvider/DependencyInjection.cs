using InfoCenter.Common.Settings;
using InfoCenter.Auth;
using InfoCenter.DataProvider.Configuration;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Repositories.Rest;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Services.Rest;
using InfoCenter.Http.Extensions;
using InfoCenter.Http.Validation;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using InfoCenter.Auth.Extensions;


namespace InfoCenter.DataProvider
{
    public static class DependencyInjection
    {
        //public static IServiceCollection AddDataProviderServices(this IServiceCollection services, 
        //    string xmlPathData, string xmlPathMetaData)
        //{
        //    services.AddSingleton<IICUsersRepository>(sp => new XmlUsersRepository(sp.GetService<IMemoryCache>()));

        //    services.AddSingleton<IICMetadataRepository>(sp => new XmlMetadataRepository(sp.GetService<IMemoryCache>(),
        //        xmlPathMetaData));

        //    services.AddSingleton<IICObjectsRepository>(sp => new XmlObjectsRepository(
        //        sp.GetService<IMemoryCache>(), xmlPathData));

        //    services.AddMemoryCache();
        //    services.AddScoped<IDataProviderService, XmlDataProviderService>();

        //    return services;
        //}

        /// <summary>
        /// Register DataProvider services.
        /// </summary>
        /// <param name="services"></param>
        /// <param name="appUrl">Base URL of the ICS REST service</param>
        /// <param name="activateQueryBackgroundService">If true, QueryExecPollingService and DynamicChangePollingService will be instantiated by DI. 
        ///     False: No registration of DynamicChangePollingService and QueryExecPollingService here.</param>
        /// <param name="schemaFolderPath">Path to folder with JSON schemas</param>
        /// <param name="mailTemplateSchemaPath">Path to mail template schema file</param>
        /// <param name="mailTemplatePath">Path to mail template file</param>
        /// <param name="options"></param>
        /// <param name="smtpSettings">SMTP settings to send email notifications</param>
        /// <returns></returns>
        public static IServiceCollection AddDataProviderServices(this IServiceCollection services, 
            string appUrl, bool activateQueryBackgroundService, string schemaFolderPath,
            string mailTemplateSchemaPath, string mailTemplatePath, string dataContainerSchemaPath, SmtpSettings? smtpSettings)
        {

            services.AddMemoryCache();

            services.AddInfoCenterAuthWithICS(appUrl, schemaFolderPath);

            services.AddSingleton<IQueryExecStateNotifier, QueryExecStateNotifier>();
            
            services.AddSingleton<IDynamicChangeNotifier, DynamicChangeNotifier>();

            services.AddSingleton<IPollTasksService, PollTasksService>();

            services.AddSingleton<IMailNotificationService, MailNotificationService>(
                sp => new MailNotificationService(sp.GetService<ILogger<MailNotificationService>>(), 
                    mailTemplateSchemaPath, mailTemplatePath, smtpSettings));

            // Create QueryExecPollingService and DynamicChangePollingService instances as hosted service.
            // If activateQueryBackgroundService is false, the caller is responsible to create QueryExecPollingService/DynamicChangePollingService instances.
            // In unit test environments without registration of hosted service by DI is not possible,
            // so the unit tests should create QueryExecPollingService/DynamicChangePollingService manually
            if (activateQueryBackgroundService)
            {
                services.AddHostedService<QueryExecPollingService>();
                services.AddHostedService<DynamicChangePollingService>();
            }

            // Register the configuration
            services.Configure<InfoCenterApiOptions>(options =>
            {
                options.BaseUrl = appUrl; // Use the existing appUrl variable
            });

            services.AddHttpClient<MetadataHttpService>();

            services.AddSingleton<ISchemaValidator>(sp => new SchemaValidator(schemaFolderPath, InfoCenterJsonSchema.key));

            //The IHttpClientFactory is injected into the IRestServiceImplementation
            //The RestServiceImplementation will get instances of the HttpClient by injected IHttpClientFactory 

            services.AddHttpClient<IRestServiceImplementation, RestServiceImplementation>(client =>
            {
                client.BaseAddress = new Uri(appUrl);
            });

            //services.AddSingleton<IICUsersRepository, RestUsersRepository>();
            services.AddScoped<IICUsersRepository, RestUsersRepository>();
            // services.AddScoped<IICMetadataRepository, RestMetadataRepository>();
            //services.AddSingleton<IICUsersRepository>(sp => new RestUsersRepository(sp.GetService<IMemoryCache>(),  appUrl));
            services.AddScoped<IICObjectsRepository, RestObjectsRepository>();

            services.AddScoped<IDataProviderService, RestDataProviderService>(sp => new RestDataProviderService(
                sp.GetService<IICUsersRepository>(),
                sp.GetService<IICObjectsRepository>(),
                sp.GetService<ILogger<RestDataProviderService>>(),
                sp.GetService<IPollTasksService>(),
                sp.GetService<IQueryExecStateNotifier>(),
                sp.GetService<IDynamicChangeNotifier>(),
                dataContainerSchemaPath
            ));

            return services;
        }
    }
}

