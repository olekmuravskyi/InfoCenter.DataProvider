using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Helpers;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Services.Rest;
using Microsoft.Extensions.Logging;

namespace InfoCenter.DataProvider.Utilities
{
    internal class NavigationMenuHelper
    {
        private readonly ILogger<RestDataProviderService>? _logger;

        internal NavigationMenuHelper(ILogger<RestDataProviderService>? logger)
        {
            _logger = logger;
        }


        #region Process Navigation Menu

        //Process the base Navigation Menu Objects of Queries, Result, Folders and Sub-Folders
        internal List<NavigationTreeItemDTO> BuildNavItemDTOs(List<NavigationTreeItemDTO> targetList,
            IEnumerable<ICObject> items, string startsWith = "")
        {
            int cntFolders = 0;
            int cntQueries = 0;
            int cntResultSets = 0;
            int cntExecutions = 0;
            foreach (var item in items)
            {
                if (item is ICFolder)
                {
                    cntFolders++;
                    AddNavigationMenuDTO(targetList, item, NavigationType.Folder);
                }
                else if (item is ICQuery)
                {
                    cntQueries++;
                    AddNavigationMenuDTO(targetList, item, NavigationType.Query);
                }
                else if (item is ICResult)
                {
                    cntResultSets++;
                    AddNavigationMenuDTO(targetList, item, NavigationType.Result);
                }
                else if (item is ICQueryExecution)
                {
                    cntResultSets++;
                    AddNavigationMenuDTO(targetList, item, NavigationType.QueryExecution);
                }
            }

            if (_logger != null && _logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    $"BuildNavItemDTOs() processed {cntFolders} folders, {cntQueries} queries, {cntResultSets} resultSets.");
            }
            return targetList;
        }

        //Add the process data into the Navigation Menu list for consumer
        internal List<NavigationTreeItemDTO> AddNavigationMenuDTO(List<NavigationTreeItemDTO> menuList, ICObject item,
            NavigationType navigationType)
        {
            if (item.Name != null)
            {
                NavigationTreeItemDTO dtoItem = new NavigationTreeItemDTO
                {
                    Id = item.Id,
                    ParentId = item.ParentFolder != null ? item.ParentFolder.Id : 0,
                    NavigationType = navigationType,
                    Name = item.Name,
                    ExecState = item.ExecState,
                    Created = item.Created,
                    LevelScope = item.LevelScope
                };
                if (item is ICQueryExecution)
                {
                    dtoItem.Attributes = (item as ICQueryExecution).Attributes;
                }
                menuList.Add(dtoItem);
            }
            return menuList;
        }
        #endregion


        #region Process Navigation Menu Items

        internal NavigationMenuItemDTO BuildNavItemDTO(ICObject item)
        {
            NavigationMenuItemDTO menuItem = NavMenuItemDTOFactory.CreateNavMenuItemDTO(item);
            menuItem.Id = item.Id;
            menuItem.Name = item.Name;
            if (item is ICResult)
            {
                var rsMenuItem = menuItem as ResultDTO;
                ICResult? rs = item as ICResult;
                if (rs != null)
                {
                    rsMenuItem.Columns = BuildNavItemColumnDTOs(rs.Columns);
                    rsMenuItem.TableName = rs.Table;
                    rsMenuItem.NavigationType = NavigationType.Result;
                    rsMenuItem.UniqueColumnName = rs.UniqueColumnName;
                    rsMenuItem.QueryId = rs.QueryId;
                    rsMenuItem.QueryExecId = rs.QueryExecId;
                    rsMenuItem.IsArchived = rs.IsArchived;
                }
            }
            else if (item is ICQuery q)
            {
                var queryMenuItem = menuItem as QueryDTO;
                if (q != null)
                {
                    queryMenuItem.Description = q.Description;
                    queryMenuItem.Parameters = BuildNavItemParameterDTOs(q.Parameters);
                    queryMenuItem.NavigationType = NavigationType.Query;
                    queryMenuItem.SortOrder = q.SortOrder;
                }
            }
            else if (item is ICQueryExecution qe)
            {
                var queryExecMenuItem = menuItem as QueryExecutionDTO;
                if (qe != null)
                {
                    queryExecMenuItem.NavigationType = NavigationType.QueryExecution;
                    queryExecMenuItem.SortOrder = qe.SortOrder;
                    queryExecMenuItem.QueryID = qe.QueryID;
                    queryExecMenuItem.ResultID = qe.ResultID;
                    queryExecMenuItem.Attributes = qe.Attributes;

                    //queryExecMenuItem.ParameterValues = qe.ParameterValues;
                    //queryMenuItem.SortOrder = q.SortOrder;
                }
            }
            else if (item is ICFolder)
            {
                var folderMenuItem = menuItem as FolderDTO;
                ICFolder? f = item as ICFolder;
                if (f != null)
                {
                    folderMenuItem.NavigationType = NavigationType.Folder;
                }
            }
            return menuItem;
        }

        internal List<ResultColumnDTO> BuildNavItemColumnDTOs(IEnumerable<ICColumn> columns)
        {
            return columns.Select(column =>
            {
                return new ResultColumnDTO
                {
                    Alias = column.Alias,
                    Column = column.Column,
                    SemanticType = MapSemanticTypeToDTO(column.SemanticType),
                    Length = column.Length,
                    Decimals = column.Decimals,
                    Function = column.Function,
                    IsNullable = column.IsNullable,
                    IsFixedLength = column.IsFixedLength
                };
            }).ToList();
        }

        private SemanticTypeDTO MapSemanticTypeToDTO(ICSemanticType ic)
        {
            var helper = MetaDataHelper.GetInstance();
            return new SemanticTypeDTO
            {
                DataType = ic.DataType,
                Semantic = ic.Semantic
            };
        }

        internal List<QueryParameterDTO> BuildNavItemParameterDTOs(Dictionary<int, ICParameter> parameters)
        {
            return parameters.Values.Select(parameter => BuildNavItemParameterDTO(parameter)).ToList();
        }

        internal QueryParameterDTO BuildNavItemParameterDTO(ICParameter parameter)
        {
            return new QueryParameterDTO(parameter.ID, parameter.Name, parameter.Description, parameter.Datatype)
            {
                Length = parameter.Length,
                Decimals = parameter.Decimals,
                Format = parameter.Format,
                Default = parameter.Default,
                Mask = parameter.Mask,
                LookupEntityId = parameter.LookupEntityId,
                LookupEntityFieldIid = parameter.LookupEntityFieldIid,
                OperandNr = parameter.OperandNr,
                Operator = parameter.Operator
            };
        }

        internal QueryExecutionDTO BuildExecutionDTO(ICQueryExecution queryExec)
        {
            QueryExecutionDTO execDto = new QueryExecutionDTO
            {
                ResultID = queryExec.ResultID,
                Id = queryExec.ID,
                IsForCount = queryExec.IsForCount,
                State = queryExec.State,
                UserID = queryExec.UserID,
                Login = queryExec.Login,
                TenantCode = queryExec.TenantCode,
                QueryID = queryExec.QueryID,
                QueryName = queryExec.QueryName,
                MaxRecords = queryExec.MaxRecords,
                ResultCount = queryExec.ResultCount,
                RequestTime = queryExec.RequestTime,
                ExecutionStartTime = queryExec.ExecutionStartTime,
                ExecutionFinishedTime = queryExec.ExecutionFinishedTime,
                ErrNr = queryExec.ErrNr,
                ErrMsg = queryExec.ErrMsg,
                ErrorTime = queryExec.ErrorTime,
                DataContainer = queryExec.DataContainer,
                Name = queryExec.Name,
                IsArchived = queryExec.IsArchived,
                Attributes = queryExec.Attributes
            };

            //Fill execution properties from the ICQuery object which was the base for the query
            ICQuery? icQuery = queryExec.Query;
            if (icQuery != null)
            {
                //Fill parameter values and metadata
                foreach (var paramValue in queryExec.ParameterValues)
                {
                    Dictionary<int, ICParameter> paramsMetadata = icQuery.Parameters;
                    if (paramsMetadata.TryGetValue(paramValue.Key, out var icParameter))
                    {
                        execDto.ParameterValues.Add(paramValue.Key,
                            new QueryParameterValueDTO(icParameter.ID, icParameter.Name, paramValue.Value, icParameter.Datatype));
                    }
                    else
                    {
                        execDto.ParameterValues.Add(paramValue.Key,
                            new QueryParameterValueDTO(paramValue.Key, paramValue.Key.ToString(), paramValue.Value, DataType.String));
                    }
                }

                //Fill the name
                execDto.Name = queryExec.Name;

            }
            return execDto;
        }

        internal IEnumerable<QueryExecutionDTO> BuildExecutionDTOs(IEnumerable<ICQueryExecution> queryExecs)
        {
            var filteredItems = queryExecs.Select(q => BuildExecutionDTO(q));
            return filteredItems;
        }

        internal LookupDTO BuildLookupDTO(ICLookup lookup)
        {
            LookupDTO lookupDto = new LookupDTO
            {
                LookupObjectId = lookup.LookupObjectId,
                Name = lookup.MetaData.Name
            };


            if (lookup.MetaData?.KeysMetaData != null)

                //Lookup keys metadata
                if (lookup.MetaData?.KeysMetaData != null)
                {
                    List<LookupKeysMetadataDTO> keysMetadataDTOs = new();
                    foreach (var keysMetaData in lookup.MetaData?.KeysMetaData ?? Enumerable.Empty<ICLookupKeysMetadata>())
                    {
                        keysMetadataDTOs.Add(new LookupKeysMetadataDTO
                        {
                            Name = keysMetaData.Name,
                            Description = keysMetaData.Description,
                            SemanticType = MapSemanticTypeToDTO(keysMetaData.SemanticType),
                            Label = keysMetaData.Label,
                            ShortLabel = keysMetaData.ShortLabel,
                            Length = keysMetaData.Length,
                            Decimals = keysMetaData.Decimals,
                            ReadOnly = keysMetaData.ReadOnly,
                            Value = keysMetaData.Value,
                            LookupEntityId = keysMetaData.LookupEntityId,
                            LookupEntityFieldIid = keysMetaData.LookupEntityFieldIid
                        });
                    }
                    lookupDto.KeysMetaData = keysMetadataDTOs;
                }

            //Lookup list metadata
            List<LookupListMetadataDTO> listMetadataDTOs = new();
            foreach (var listMetaData in lookup.MetaData?.ListMetaData ?? Enumerable.Empty<ICLookupListMetadata>())
            {
                listMetadataDTOs.Add(new LookupListMetadataDTO
                {
                    Name = listMetaData.Name,
                    Label = listMetaData.Label,
                    ShortLabel = listMetaData.ShortLabel,
                    Length = listMetaData.Length,
                    Decimals = listMetaData.Decimals,
                    ColumnIndex = listMetaData.ColumnIndex,
                    Description = listMetaData.Description,
                    SemanticType = MapSemanticTypeToDTO(listMetaData.SemanticType)
                });
            }
            lookupDto.ListMetaData = listMetadataDTOs;

            //Lookup list values
            if (lookup.LookupList != null)
            {
                lookupDto.LookupList = new LookupListDTO
                {
                    Items = lookup.LookupList.ToList(), //copy as is
                    RecordCount = lookup.RecordCount.Value,
                    TotalRecordCount = lookup.TotalRecordCount.Value
                };
            }

            return lookupDto;
        }

        #endregion

    }
}
