using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace InfoCenter.DataProvider.Utilities
{
    /// <summary>
    /// Provides utility methods for safely parsing JSON strings using both Newtonsoft and System.Text.Json libraries.
    /// </summary>
    public static class JsonParsingUtility
    {
        /// <summary>
        /// Parses a JSON string into a Newtonsoft JObject with exception handling.
        /// </summary>
        /// <param name="jsonString">The JSON string.</param>
        /// <returns>The parsed JObject.</returns>
        /// <exception cref="DataProviderException">If parsing fails.</exception>
        public static JObject ParseToJObject(string jsonString)
        {
            try
            {
                return JObject.Parse(jsonString);
            }
            catch (Exception ex)
            {
                throw new DataProviderException("Failed to parse JSON into JObject.",
                    ErrCodes.JsonParsingError, ex);
            }
        }

        /// <summary>
        /// Parses a JSON string into a System.Text.Json.Nodes.JsonObject.
        /// </summary>
        /// <param name="jsonString">The JSON string.</param>
        /// <returns>The parsed JsonObject.</returns>
        /// <exception cref="DataProviderException">If parsing fails.</exception>
        public static JsonObject ParseToJsonObject(string jsonString)
        {
            try
            {
                var options = new JsonNodeOptions { PropertyNameCaseInsensitive = true };
                var documentOptions = new JsonDocumentOptions { AllowTrailingCommas = true };
                var node = JsonNode.Parse(jsonString, options, documentOptions);
                if (node is JsonObject obj)
                    return obj;

                throw new DataProviderException("The provided JSON is not a valid JsonObject.",
                    ErrCodes.JsonParsingError);
            }
            catch (Exception ex)
            {
                throw new DataProviderException("Failed to parse JSON into JsonObject.",
                    ErrCodes.JsonParsingError, ex);
            }
        }

        /// <summary>
        /// Safely extracts a property from a JsonElement as a string.
        /// </summary>
        /// <param name="element">The JsonElement to extract from.</param>
        /// <param name="propertyName">The property name.</param>
        /// <returns>The property value as string, or null if not found.</returns>
        public static string? GetStringProperty(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();

            return null;
        }
    }
}
