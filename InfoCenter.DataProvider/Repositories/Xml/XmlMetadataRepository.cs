using InfoCenter.DataProvider.Enums;
using InfoCenter.DataProvider.Models.Constant;
using InfoCenter.DataProvider.Models.DTOs;
using InfoCenter.DataProvider.Models.XmlObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;

namespace InfoCenter.DataProvider.Repositories.Rest
{
    internal class XmlMetadataRepository : IICMetadataRepository
    {
        const string groupsCacheKey = "ICMetadata_Groups_Cache";
        const string entitiesCacheKey = "ICMetadata_Entities_Cache";
        const string logObjectsCacheKey = "ICMetadata_LogObjects_Cache";
        const string relationsCacheKey = "ICMetadata_Relations_Cache";
        const string fieldDefsCacheKey = "ICMetadata_FieldDefs_Cache";

        private readonly IMemoryCache _cache;
        private readonly string _xmlMetaDataPath;
        
        public XmlMetadataRepository(IMemoryCache cache, string xmlMetaDataFolder) 
        {
            _cache = cache;            
            _xmlMetaDataPath = xmlMetaDataFolder;
        }

        public async Task<Dictionary<string, int>?> GetGroups(string token)
        {            
            var cachedData = _cache.Get<Dictionary<string, int>>(groupsCacheKey);
            if (cachedData == null)
                await LoadData(token);
            return _cache.Get<Dictionary<string, int>>(groupsCacheKey);
        }

        public async Task<Dictionary<int, Entity>?> GetEntities(string token)
        {
            var cachedData = _cache.Get<Dictionary<int,Entity>>(entitiesCacheKey);
            if (cachedData == null)
                await LoadData(token);
            return _cache.Get<Dictionary<int,Entity>>(entitiesCacheKey);
        }

        public async Task<List<Relation>?> GetRelations(string token)
        {
            var cachedData = _cache.Get<List<Relation>>(relationsCacheKey);
            if (cachedData == null)
                await LoadData(token);
            return _cache.Get<List<Relation>>(relationsCacheKey);
        }


        public async Task<List<LogicalObject>?> GetLogicalObjects(string token)
        {
            var cachedData = _cache.Get<List<LogicalObject>>(logObjectsCacheKey);
            if (cachedData == null)
                await LoadData(token);
            return _cache.Get<List<LogicalObject>>(logObjectsCacheKey);
        }

        public async Task<Dictionary<int, FieldDef>?> GetFieldDefs(string token)
        {
            var cachedData = _cache.Get<Dictionary<int, FieldDef>>(fieldDefsCacheKey);
            if (cachedData == null)
                await LoadData(token);
            return _cache.Get<Dictionary<int, FieldDef>>(fieldDefsCacheKey);
        }

        public async Task<FieldDef?> GetFieldDef(string token, int entityId, int fieldUsageID)
        {
            FieldDef? fieldDef = null;
            var entities = await GetEntities(token);
            var fieldDefs = await GetFieldDefs(token);
            //Find Entity by ID
            if (entities != null && fieldDefs != null && entities.TryGetValue(entityId, out var entity) && entity != null)
            {
                //Find Field usage in the entity
                if (entity.EntId == entityId && entity.FieldUsages.TryGetValue(entity.EntId, out var fieldUsage))
                {
                    //Find FieldDef by FieldUsage.FieldDefId
                    if (fieldDefs.TryGetValue(fieldUsage.FieldDefId, out var fieldDefinition))
                    {
                        fieldDef = fieldDefinition;
                    }
                }
            }
            return fieldDef;
        }

        public async Task LoadData(string token)
        {
            //var cacheEntryOptions = new MemoryCacheEntryOptions()
            //    .SetAbsoluteExpiration(TimeSpan.FromMinutes(30));

            using (FileStream fsFields = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICFieldXmlFilePath}", FileMode.Open))
            using (FileStream fsEntities = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICEntityXmlFilePath}", FileMode.Open))
            using (FileStream fsEntityDetails = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICEntityDetailsXmlFilePath}", FileMode.Open))
            using (FileStream fsLogObjects = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICLogicalObjectXmlFilePath}", FileMode.Open))
            using (FileStream fsLogObjectDetails = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICLogicalObjectDetailsXmlFilePath}", FileMode.Open))
            using (FileStream fsRelations = new FileStream
                ($"{_xmlMetaDataPath}{XmlFilePaths.ICRelationXmlFilePath}", FileMode.Open))
            {
                XmlDocument docFields = new XmlDocument();
                docFields.Load(fsFields);
                var docFieldsNsMgr = new XmlNamespaceManager(docFields.NameTable);
                docFieldsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                XmlDocument docEntities = new XmlDocument();
                docEntities.Load(fsEntities);
                var docEntitiesNsMgr = new XmlNamespaceManager(docEntities.NameTable);
                docEntitiesNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                XmlDocument docEntDetails = new XmlDocument();
                docEntDetails.Load(fsEntityDetails);
                var docEntDetailsNsMgr = new XmlNamespaceManager(docEntDetails.NameTable);
                docEntDetailsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                XmlDocument docLogObjects = new XmlDocument();
                docLogObjects.Load(fsLogObjects);
                var docLogObjectsNsMgr = new XmlNamespaceManager(docLogObjects.NameTable);
                docLogObjectsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                XmlDocument docLogObjectDetails = new XmlDocument();
                docLogObjectDetails.Load(fsLogObjectDetails);
                var docLogObjectDetailsNsMgr = new XmlNamespaceManager(docLogObjectDetails.NameTable);
                docLogObjectDetailsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                XmlDocument docRelations = new XmlDocument();
                docRelations.Load(fsRelations);
                var docRelationsNsMgr = new XmlNamespaceManager(docRelations.NameTable);
                docRelationsNsMgr.AddNamespace("IC", "http://infocenter.transware.de/metadata/ic_metadata");

                //Parse field defs and field def groups

                Dictionary<int, FieldDef> fieldDefs = new Dictionary<int, FieldDef>();
                
                XmlNodeList xmlFieldDefs = docFields.SelectNodes("//IC:Fields/IC:Field", docFieldsNsMgr);
                foreach (XmlNode xmlFieldDef in xmlFieldDefs)
                {
                    var fieldDef = new FieldDef
                    {
                        FieldDefId = int.Parse(xmlFieldDef.Attributes["FLDID"].Value),
                        DataType = xmlFieldDef.Attributes["FLDTYPE"].Value,
                        Length = int.Parse(xmlFieldDef.Attributes["FLDLEN"].Value),
                        Decimals = int.Parse(xmlFieldDef.Attributes["FLDDEC"].Value)
                    };
                    fieldDefs[fieldDef.FieldDefId] = fieldDef;
                }
                _cache.Set(fieldDefsCacheKey, fieldDefs);//, cacheEntryOptions);

                //Parse entities and entity groups

                Dictionary<string, int> entGroups = new Dictionary<string, int>();
                Dictionary<int, Entity> entities = new Dictionary<int, Entity>();
                int grpId = 0;
                XmlNodeList? xmlEntities = docEntities.SelectNodes("//IC:Entities/IC:Entity", docEntitiesNsMgr);
                foreach (XmlNode xmlEntity in xmlEntities)
                {
                    string groupName = xmlEntity.Attributes["ENTNAME"].Value.Split('_')[0];
                    string entName = xmlEntity.Attributes["ENTNAME"].Value.Split('_')[1];

                    if (!entGroups.ContainsKey(groupName))
                        entGroups[groupName] = ++grpId;

                    var entity = new Entity
                    {
                        EntId = int.Parse(xmlEntity.Attributes["ENTID"].Value),
                        EntName = entName,
                        GroupId = grpId
                        //ModList = xmlEntity.Attributes["MODLIST"].Value
                    };

                    XmlNode? xmlFieldDetails = docEntDetails.SelectSingleNode(
                        $"//IC:entities/IC:entity[@entid='{entity.EntId}']", docEntDetailsNsMgr);
                    if (xmlFieldDetails != null)
                        entity.Visible = xmlFieldDetails.Attributes["visible"].Value;

                    XmlNodeList? xmlFields = docEntDetails.SelectNodes(
                        $"//IC:entities/IC:entity[@entid='{entity.EntId}']/IC:table/IC:field",
                        docEntDetailsNsMgr);
                    foreach (XmlNode xmlField in xmlFields)
                    {
                        var fieldUsage = new FieldUsage(xmlField);
                        entity.FieldUsages[fieldUsage.FieldUsageId] = fieldUsage;
                    }
                    entities[entity.EntId] = entity;
                }
                _cache.Set(groupsCacheKey, entGroups);//, cacheEntryOptions);
                _cache.Set(entitiesCacheKey, entities);//, cacheEntryOptions);

                //Parse logical objects (=views)
                List<LogicalObject> logObjects = new List<LogicalObject>();
                XmlNodeList? xmlLogObjects = docLogObjects.SelectNodes(
                    "//IC:LogicalObjects/IC:LogicalObject", docLogObjectsNsMgr);
                foreach (XmlNode xmlLogObject in xmlLogObjects)
                {
                    var logObj = new LogicalObject
                    {
                        LogicalObjectId = int.Parse(xmlLogObject.Attributes["LOID"].Value),
                        EntityDefId = int.Parse(xmlLogObject.Attributes["ENTID"].Value),
                        LogicalName = xmlLogObject.Attributes["LONAME"].Value,
                        //MODLIST = xmlEntity.Attributes["MODLIST"].Value
                    };
                    XmlNodeList? xmlFields = docLogObjectDetails.SelectNodes(
                        $"//IC:los/IC:lo[@LOID='{logObj.LogicalObjectId}']/IC:field",
                        docLogObjectDetailsNsMgr);
                    foreach (XmlNode xmlField in xmlFields)
                    {
                        logObj.FieldUsageIDs.Add(int.Parse(xmlField.Attributes["iid"].Value));
                    }
                    logObjects.Add(logObj);
                }
                _cache.Set(logObjectsCacheKey, logObjects);//, cacheEntryOptions);

                //Parse relations

                List<Relation> relations = new List<Relation>();
                XmlNodeList? xmlRels = docRelations.SelectNodes("//IC:Relations/IC:Relation", docRelationsNsMgr);
                foreach (XmlNode xmlRel in xmlRels)
                {
                    var relation = new Relation
                    {
                        PRNAME = xmlRel.Attributes["PRNAME"].Value,
                        PRID = int.Parse(xmlRel.Attributes["PRID"].Value),
                        ENTID_M = int.Parse(xmlRel.Attributes["ENTID_M"].Value),
                        ENTID_S = int.Parse(xmlRel.Attributes["ENTID_S"].Value),
                        RELVISIBLE = xmlRel.Attributes["RELVISIBLE"].Value
                    };
                    relations.Add(relation);
                }
                _cache.Set(relationsCacheKey, relations);//, cacheEntryOptions);
            }
        }
    }
}
