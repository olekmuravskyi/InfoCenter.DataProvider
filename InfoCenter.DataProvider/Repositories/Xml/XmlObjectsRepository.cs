using InfoCenter.DataProvider.Enums;
using InfoCenter.DataProvider.Models.Constant;
using InfoCenter.DataProvider.Models.XmlObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.Caching.Memory;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
using System.Xml;
using static System.Net.Mime.MediaTypeNames;
using System.ComponentModel.DataAnnotations;


namespace InfoCenter.DataProvider.Repositories.Xml
{
    public sealed class XmlObjectsRepository : IICObjectsRepository
    {
        private readonly IMemoryCache _cache;
        private readonly string _xmlDataPath;
        //Semaphore to prevent race conditions during build of cache
        private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);

        public XmlObjectsRepository(IMemoryCache cache, string xmlDataPath)
        {
            _cache = cache;
            _xmlDataPath = xmlDataPath;
        }

        public async Task<IEnumerable<ICObject>> GetICObjects(string token, int rootFolderId)
        {
            return await GetICObjects(token, rootFolderId, true, new List<NavigationType>() {
                    NavigationType.Folder, NavigationType.Query, NavigationType.Result});
        }

        public async Task<IEnumerable<ICObject>> GetICObjects(string token, int rootFolderId,
            bool recursive, IEnumerable<NavigationType> objectTypes, string startsWith = "")
        {
            //Cache of objects (folder tree, queries, results) is session specific
            string cacheKey = $"ICObjects_Cache_{token}";
            ObjectsCollection? cachedData;
            List<ICObject> items = new List<ICObject>();
            if (!_cache.TryGetValue(cacheKey, out cachedData))
            {
                await _semaphore.WaitAsync();
                try
                {
                    // Double-check cache to avoid redundant data fetch
                    if (!_cache.TryGetValue(cacheKey, out cachedData))
                        await LoadData(token, rootFolderId, recursive, cacheKey);
                    _cache.TryGetValue(cacheKey, out cachedData);
                }
                finally
                {
                    _semaphore.Release();
                }
            }
            if (cachedData != null)
                items = cachedData.GetObjects(rootFolderId, recursive,
                    objectTypes.Contains(NavigationType.Folder),
                    objectTypes.Contains(NavigationType.Query),
                    objectTypes.Contains(NavigationType.Result),
                    startsWith);
            return items;
        }

        public async Task<ICObject?> GetICObjectDetails(string token, int rootFolderId,
            int objectId, NavigationType navigationType)
        {
            //Cache of objects (folder tree, queries, results) is session specific by token
            string cacheKey = $"ICObjects_Cache_{token}";
            ObjectsCollection? cachedCollection;
            List<ICObject> items = new List<ICObject>();
            ICObject? objectItem = null;
            if (!_cache.TryGetValue(cacheKey, out cachedCollection))
            {
                await _semaphore.WaitAsync();
                try
                {
                    // Double-check cache to avoid redundant data fetch
                    if (!_cache.TryGetValue(cacheKey, out cachedCollection))
                        await LoadData(token, rootFolderId, 
                            true, // cache does not exist anymore -> reload object structure recursively
                            cacheKey);
                    _cache.TryGetValue(cacheKey, out cachedCollection);
                }
                finally
                {
                    _semaphore.Release();
                }
            }
            if (cachedCollection != null)
            {
                if (navigationType == NavigationType.Query)
                    objectItem = cachedCollection.GetQuery(objectId);
                else if (navigationType == NavigationType.Result)
                    objectItem = cachedCollection.GetResultSet(objectId);
                else if (navigationType == NavigationType.Folder)
                    objectItem = cachedCollection.GetFolder(objectId);
            }
            return objectItem;
        }


        public async Task<ObjectsCollection> LoadData(string token, int rootFolderId, bool recursive, string cacheKey)
        {
            using (FileStream fsObjects = new FileStream
                ($"{_xmlDataPath}{XmlFilePaths.ICObjectsXmlFilePath}", FileMode.Open))
            {
                XmlDocument docObjects = new XmlDocument();
                docObjects.Load(fsObjects);
                var docFieldsNsMgr = new XmlNamespaceManager(docObjects.NameTable);
                docFieldsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/ic_objects");

                //Parse field defs and field def groups
                
                XmlNode? rootNode = rootFolderId > 0 ?
                    docObjects.SelectSingleNode($"//IC:ObjectsCollection/.//IC:ICFolder[@id='{rootFolderId}']", docFieldsNsMgr)
                    : docObjects.DocumentElement;
                var icObjects = new ObjectsCollection();
                //Virtual folder representing the root of current user
                ICFolder virtualRootFolder = new ICFolder(rootFolderId, icObjects, null)
                {
                    DetailsLoaded = false //delayed loading of details per object
                };
                
                if (rootNode != null)
                {
                    await LoadChildren(rootNode, docFieldsNsMgr, virtualRootFolder, recursive, icObjects);
                }

                var cacheEntryOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(TimeSpan.FromMinutes(1)); //Tree cached for short intervall of 1 min
                _cache.Set(cacheKey, icObjects, cacheEntryOptions);

                return icObjects;
            }
        }

        private async Task LoadColumns(XmlNode parent, XmlNamespaceManager nsManager, 
            List<ICColumn> targetColumnList)
        {
            XmlNode columnsNode = parent.SelectSingleNode("IC:ICColumns", nsManager);
            if (columnsNode != null)
            {
                foreach (XmlNode xmlColumn in columnsNode.ChildNodes)
                {
                    if (xmlColumn.NodeType == XmlNodeType.Element)
                    {
                        ICColumn col = new ICColumn()
                        {
                            Alias = xmlColumn.Attributes["alias"].Value,
                            Column = xmlColumn.Attributes["column"].Value,
                            Length = int.Parse(xmlColumn.Attributes["length"].Value)
                        };
                        string xmlColDataType = xmlColumn.Attributes["datatype"].Value;
                        col.Datatype = MetaDataHelper.GetInstance().TryGetDataTypeFromColumnType(xmlColDataType);
                        targetColumnList.Add(col);
                    }
                }
            }
        }

        private async Task LoadParams(XmlNode parent, XmlNamespaceManager nsManager, ICQuery? query)
        {
            XmlNode paramsNode = parent.SelectSingleNode("IC:ICParameters", nsManager);
            if (paramsNode != null && query != null)
            {
                foreach (XmlNode xmlParam in paramsNode.ChildNodes)
                {
                    if (xmlParam.NodeType == XmlNodeType.Element)
                    {
                        string colName = xmlParam.Attributes["column_ref"]?.Value;
                        ICColumn? col = colName != null ? query.Columns.FirstOrDefault<ICColumn>(
                                c => c.Column == xmlParam.Attributes["column_ref"].Value) : null;

                        //In the XML mockup data the parameter metadata is retrieved from the referenced column.
                        ICParameter param = new ICParameter(query)
                        {
                            Name = xmlParam.Attributes["name"].Value,
                        };
                        if (col != null)
                        {
                            param.Datatype = MetaDataHelper.GetInstance().TryGetDataTypeFromColumnType(col.Datatype);
                            param.Length = col.Length;
                            param.Decimals = col.Decimals;
                        }
                        if (xmlParam.Attributes["operator"] != null)
                            param.Operator = xmlParam.Attributes["operator"].Value;
                        if (xmlParam.Attributes["text"] != null)
                            param.Alias = xmlParam.Attributes["text"].Value;
                    }
                }
            }
        }

        private async Task LoadChildren(XmlNode xmlParent, XmlNamespaceManager nsManager, ICFolder folder,
            bool recursive, ObjectsCollection objCollection)
        {
            foreach (XmlNode childNode in xmlParent.ChildNodes)
            {
                if (childNode.Name == "ICResult") // result set
                {
                    if (int.TryParse(childNode?.Attributes["id"].Value, out int id))
                    {
                        ICResult rs = new ICResult(id, objCollection, folder)
                        {
                            Name = childNode.Attributes["name"].Value,
                            Table = childNode.Attributes["table"].Value
                        };
                        await LoadColumns(childNode, nsManager, rs.Columns);
                    }
                }
                else if (childNode.Name == "ICQuery") // query
                {
                    if (int.TryParse(childNode?.Attributes["id"].Value, out int id))
                    {
                        ICQuery query = new ICQuery(id, objCollection, folder)
                        {
                            Name = childNode.Attributes["name"].Value,
                            Table = childNode.Attributes["mockup_table"].Value
                        };
                        await LoadColumns(childNode, nsManager, query.Columns);
                        await LoadParams(childNode, nsManager, query);
                    }
                }
                else if (childNode.Name == "ICFolder") // folder
                {
                    if (int.TryParse(childNode?.Attributes["id"].Value, out int id))
                    {
                        ICFolder subFolder = new ICFolder(id, objCollection, folder)
                        {
                            Name = childNode.Attributes["name"].Value
                        };
                        //TODO: Load columns here
                        
                        //recursive load of children objects
                        if (recursive)
                            await LoadChildren(childNode, nsManager, subFolder, recursive, objCollection);
                    }
                }                        
            }
        }

        public async Task<int> ExecuteQueryAsync(string token, int queryId,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending)
        {
            throw new NotImplementedException();
        }

        public async Task<ICQueryExecution> GetQueryStateAsync(string token, int queryExecId)
        {
            throw new NotImplementedException();
        }
    }
}
