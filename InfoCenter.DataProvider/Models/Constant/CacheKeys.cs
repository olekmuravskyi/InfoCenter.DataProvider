namespace InfoCenter.DataProvider.Models.Constant
{
    /// <summary>
    /// Contains constant cache key names used for storing metadata in the InfoCenter data provider.
    /// </summary>
    public class CacheKeys
    {
        /// <summary>
        /// Cache key for storing group metadata.
        /// </summary>
        public const string Groups = "ICMetadata_Groups_Cache";

        /// <summary>
        /// Cache key for storing entity metadata.
        /// </summary>
        public const string Entities = "ICMetadata_Entities_Cache";

        /// <summary>
        /// Cache key for storing log object metadata.
        /// </summary>
        public const string LogObjects = "ICMetadata_LogObjects_Cache";

        /// <summary>
        /// Cache key for storing relation metadata.
        /// </summary>
        public const string Relations = "ICMetadata_Relations_Cache";

        /// <summary>
        /// Cache key for storing field definition metadata.
        /// </summary>
        public const string FieldDefs = "ICMetadata_FieldDefs_Cache";
    }
}
