namespace InfoCenter.DataProvider.Models.Constant
{
    /// <summary>
    /// Contains constant API endpoint paths used by the InfoCenter data provider.
    /// </summary>
    public class ApiEndPoints
    {
        /// <summary>
        /// The relative URL path for retrieving metadata from the InfoCenter API.
        /// </summary>
        public const string GetMetadata = "/api/infocenter/v1/get-metadata";

        /// <summary>
        /// The relative URL path for logging in to the InfoCenter API.
        /// </summary>
        public const string Login = "/api/service/v1/login";


        /// <summary>
        /// The relative URL path for logging in to the InfoCenter API.
        /// </summary>
        public const string LoginDelegate = "/api/service/v1/login-delegate";

        /// <summary>
        /// The relative URL path for logging out of the InfoCenter API.
        /// </summary>
        public const string Logout = "/api/service/v1/logout";

        /// <summary>
        /// The relative URL path for retrieving an object by its path.
        /// </summary>
        public const string GetObjectByPath = "/api/infostore/v1/get-object-by-path";

        /// <summary>
        /// The relative URL path for retrieving an object by its ID.
        /// </summary>
        public const string GetObjectById = "/api/infostore/v1/get-object";

        /// <summary>
        /// The relative URL path for creating folder.
        /// </summary>
        public const string CreateFolder  = "/api/infostore/v1/create-folder";

        /// <summary>
        /// The relative URL path for retrieving the children of a folder object.
        /// </summary>
        public const string GetChildren = "/api/infostore/v1/get-children";

        /// <summary>
        /// The relative URL path for retrieving a query definition by ID.
        /// </summary>
        public const string GetQuery = "/api/infocenter/v1/get-query";

        /// <summary>
        /// The relative URL path for import of a query.
        /// </summary>
        public const string ImportQuery = "/api/infocenter/v1/import-query";

        /// <summary>
        /// The relative URL path for remove of a query.
        /// </summary>
        public const string RemoveQuery = "/api/infocenter/v1/remove-query";

        /// <summary>
        /// The relative URL path for remove of a query.
        /// </summary>
        public const string RemoveResult = "/api/infocenter/v1/remove-result";

        /// <summary>
        /// The relative URL path for remove of a query.
        /// </summary>
        public const string RemoveExecution= "/api/infocenter/v1/remove-execution";

        /// <summary>
        /// The relative URL path for restoring an archived query execution.
        /// </summary>
        public const string RestoreExecution = "/api/infocenter/v1/restore-execution";

        /// <summary>
        /// The relative URL path for renaming a query execution.
        /// </summary>
        public const string RenameExecution = "/api/infocenter/v1/rename-execution";

        /// <summary>
        /// The relative URL path for renaming a query execution.
        /// </summary>
        public const string SetExecutionAttributes = "/api/infocenter/v1/set-execution-attrs";


        /// <summary>
        /// The relative URL path for retrieving a query execution state.
        /// </summary>
        public const string GetExecution = "/api/infocenter/v1/get-execution";

        /// <summary>
        /// The relative URL path for retrieving all query execution states for a user.
        /// </summary>
        public const string GetExecutions = "/api/infocenter/v1/get-executions";

        /// <summary>
        /// The relative URL path for executing a query.
        /// </summary>
        public const string ExecuteQuery = "/api/infocenter/v1/exec-query";

        /// <summary>
        /// The relative URL path for retrieving the result of a query execution.
        /// </summary>
        public const string GetResult = "/api/infocenter/v1/get-result";

        /// <summary>
        /// The relative URL path for creating a lookup.
        /// </summary>
        public const string CreateLookup = "/api/infocenter/v1/create-lookup";

        /// <summary>
        /// The relative URL path for retrieving lookup data, returns its list of data.
        /// </summary>
        public const string GetLookup = "/api/infocenter/v1/get-lookup";

        /// <summary>
        /// The relative URL path for releasing a lookup object.
        /// </summary>
        public const string ReleaseLookup = "/api/infocenter/v1/release-lookup";

        /// <summary>
        /// The relative URL path for releasing a lookup object.
        /// </summary>
        public const string InstanceSettings = "/api/service/v1/instance-settings";

    }
}
