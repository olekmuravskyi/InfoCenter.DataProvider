using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using InfoCenter.Common.DTOs;
using InfoCenter.DataProvider.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using InfoCenter.Common.ICSObjects;
using System.Collections.Generic;
using YamlDotNet.Core.Tokens;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace InfoCenter.DataProvider.WebAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class NavigationMenuController : ControllerBase
    {
        private IDataProviderService _dataProviderService;
        private IQueryExecStateNotifier _queryStateNotifier;
        private IDynamicChangeNotifier _dynChangeNotifier;

        public NavigationMenuController(IDataProviderService dataProviderService,
            IQueryExecStateNotifier queryExecStateNotifier,
            IDynamicChangeNotifier dynamicChangeNotifier)
        {
            _dataProviderService = dataProviderService;
            _queryStateNotifier = queryExecStateNotifier;
            _dynChangeNotifier = dynamicChangeNotifier;
        }


		// GET: api/<NavigationMenuController>
		[HttpGet("{token}/{loadStatic}/{loadDynamic}")]
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>>Get(
            [FromRoute] string token,
            [FromRoute] bool loadStatic,
            [FromRoute] bool loadDynamic)
        {
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;
            return await _dataProviderService.GetNavigationMenuItems(sessionContextDTO, new[] 
                { NavigationType.Folder, NavigationType.Query, NavigationType.Result, NavigationType.QueryExecution },
                loadStatic, loadDynamic);
        }

        // GET: api/<NavigationMenuController>
        [HttpGet("Details/{token}/{id}/{idNavigationType}/{requestedNavigationType}")]
        public async Task<Response<NavigationMenuItemDTO>> GetNavigationMenuItem(string token,
			int id, NavigationType idNavigationType, NavigationType requestedNavigationType)
        {
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;
            return await _dataProviderService.GetNavigationMenuItem(sessionContextDTO, id, idNavigationType, requestedNavigationType);
        }

        // GET: api/<NavigationMenuController>
        [HttpGet("Result/{token}/{id}/{idNavigationType}")]
        public async Task<Response<ResultDTO>> GetResultItem(string token,
            int id, NavigationType idNavigationType)
        {
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;
            return await _dataProviderService.GetResult(sessionContextDTO, id, idNavigationType);
        }

        // GET: api/<NavigationMenuController>
        [HttpGet("Query/{token}/{id}")]
        public async Task<Response<QueryDTO>> GetQueryItem(string token,
            int id)
        {
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;
            return await _dataProviderService.GetQuery(sessionContextDTO, id);
        }

        // GET: api/<NavigationMenuController>
        [HttpGet("Execute/{token}/{queryId}")]
        public async Task<Response<QueryExecutionDTO>> ExecuteQuery(string token,
            int queryId)
        {
            Response<QueryExecutionDTO>? ret = null; 
            Dictionary<int, string> queryParameters = new Dictionary<int, string>
                    {
                        { 1, "3910"}, // customer_id
                        { 2, "20250101"}, // target_date
                        { 3, "0"} // bvariante                        
                    };
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;

            var queryExecStateRes = await _dataProviderService.ExecuteQuery(sessionContextDTO, queryId, queryParameters, null, false);
            var queryStateExec = queryExecStateRes.Data as QueryExecutionDTO;
            
            QueryStateType curState = QueryStateType.NOT_INITIALIZED;

            //Subscribe to completion of query execution
            _queryStateNotifier.Subscribe(queryStateExec.Id, async (execId, newState) =>
            {
                var queryExecFinishedRes = await _dataProviderService.GetExecutionAsync(sessionContextDTO, queryStateExec.Id);
                ret = queryExecFinishedRes;
                curState = queryExecFinishedRes.Data.State;
            });

            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                Task.Delay(150);
            }

            return ret;
        }

        // GET: api/<NavigationMenuController>
        [HttpGet("ExecuteDynamicChanges/{token}/{queryId}")]
        public async Task<Response<QueryExecutionDTO>> ExecuteQueryDynChanges(string token,
            int queryId)
        {
            Response<QueryExecutionDTO>? ret = null;
            Dictionary<int, string> queryParameters = new Dictionary<int, string>
                    {
                        { 1, "3910"}, // customer_id
                        { 2, "20250101"}, // target_date
                        { 3, "0"} // bvariante
                    };
            SessionContextDTO sessionContextDTO = new SessionContextDTO();
            sessionContextDTO.SessionToken = token;

            var queryExecStateRes = await _dataProviderService.ExecuteQuery(sessionContextDTO, queryId, queryParameters, null, false);
            var queryStartStateExec = queryExecStateRes.Data as QueryExecutionDTO;            
            QueryStateType curState = queryStartStateExec?.State ?? QueryStateType.NOT_INITIALIZED;
            
            //Subscribe to completion of query execution
            _dynChangeNotifier.Subscribe(token, async (sessionToken, newLastChange, changes) =>
            {
                //Check in the changes if the started execution finished
                if (changes != null && queryStartStateExec != null)
                {
                    //Check if the started execution is among updated executions
                    var navItemUpdatedDto = changes.FirstOrDefault(
                        changesData => (changesData.Id == queryStartStateExec.Id));
                    if (navItemUpdatedDto != null)
                    {
                        ret = await _dataProviderService.GetExecutionAsync(sessionContextDTO, navItemUpdatedDto.Id);
                        if (ret.Data != null)
                            curState = ret.Data.State;
                        else
                            curState = QueryStateType.FAILED;
                    }
                }
                else
                {
                    curState = QueryStateType.FAILED;
                }
            });

            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                Task.Delay(200);
            }

            return ret;
        }
    }
}
