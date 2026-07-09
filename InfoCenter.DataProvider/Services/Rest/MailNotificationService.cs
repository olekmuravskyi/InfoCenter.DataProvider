using InfoCenter.Common.Settings;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.Mail;
using InfoCenter.Mail.Enums;
using InfoCenter.Mail.Services;
using InfoCenter.Yaml.Validator;
using Microsoft.Extensions.Logging;


namespace InfoCenter.DataProvider.Services.Rest
{
    public class MailNotificationService : IMailNotificationService
    {
        private readonly ILogger<MailNotificationService> _logger;
        string _schemaPath;
        private string _yamlPath;
        private MessageFactory? _messageFactory;
        private SmtpSettings _smtpSettings;

        public MailNotificationService(ILogger<MailNotificationService> logger, string mailTemplateSchemaPath, 
            string mailTemplatePath, SmtpSettings smtpSettings)
        {
            _logger = logger;
            _smtpSettings = smtpSettings;
            //string basePath = AppDomain.CurrentDomain.BaseDirectory;
            _schemaPath = mailTemplateSchemaPath; //Path.Combine(basePath, mailTemplateSchemaPath);
            _yamlPath = mailTemplatePath; // Path.Combine(basePath, mailTemplatePath);
            var yamlValidator = new YamlValidator(_schemaPath);
            var validationResult = yamlValidator.ValidateFromFile(_yamlPath);
            if (!validationResult.IsValid)
            {
                _logger.LogWarning("YAML validation failed for email template.");
                foreach (var error in validationResult.Errors)
                {
                    _logger.LogWarning($" - {error}");
                }
            }
            else
            {
                 _messageFactory = new MessageFactory(_yamlPath);
            }
        }

        public async Task NotifyAsync(string? resultName, int? execId, DateTime? finishTime, 
            QueryNotificationParameters notificationParams)
        {
            try
            {
                if (!string.IsNullOrEmpty(_yamlPath))
                {
                    var parameters = notificationParams.MailParameters; //pass through all parameters supplied in ExecuteQueryAsync
                    parameters["result-name"] = resultName ?? string.Empty;
                    parameters["time-finished"] = (finishTime?.ToLocalTime() ?? DateTime.Now).ToString("dd.MM.yyyy HH:mm:ss");
                    var message = _messageFactory.BuildMessage(MessageId.RESULT_AVAILABLE, parameters);
                    var mailService = new MailSmtpService(_smtpSettings);

                    await Task.Run(() =>
                    {
                        mailService.SendEmail(message, notificationParams.MailRecipient);
                        _logger.LogInformation($"[QueryExecutionNotificationService] Email sent for query result " +
                            $"{resultName} to {notificationParams.MailRecipient}");
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send notification for query {execId}");
            }
        }
    }

}
