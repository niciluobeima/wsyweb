using System;

namespace Wsy.Common.Result
{
    /// <summary>
    /// 统一返回结构。所有 Ajax 接口和 WebAPI 都返回这个形状，
    /// 前端只需要看 code 是否等于 0。
    /// </summary>
    public class ApiResult
    {
        /// <summary>0 = 成功，其它 = 失败</summary>
        public int Code { get; set; }

        /// <summary>提示信息</summary>
        public string Message { get; set; }

        /// <summary>业务数据</summary>
        public object Data { get; set; }

        public bool Success
        {
            get { return Code == 0; }
        }

        public static ApiResult Ok(object data = null, string message = "操作成功")
        {
            return new ApiResult { Code = 0, Message = message, Data = data };
        }

        public static ApiResult Fail(string message, int code = -1)
        {
            return new ApiResult { Code = code, Message = message };
        }
    }

    /// <summary>带泛型的返回结构，方便后端强类型构造。</summary>
    public class ApiResult<T>
    {
        public int Code { get; set; }

        public string Message { get; set; }

        public T Data { get; set; }

        public bool Success
        {
            get { return Code == 0; }
        }

        public static ApiResult<T> Ok(T data, string message = "操作成功")
        {
            return new ApiResult<T> { Code = 0, Message = message, Data = data };
        }

        public static ApiResult<T> Fail(string message, int code = -1)
        {
            return new ApiResult<T> { Code = code, Message = message };
        }
    }

    /// <summary>分页返回结构。</summary>
    public class PagedResult<T>
    {
        /// <summary>当前页数据</summary>
        public System.Collections.Generic.List<T> Items { get; set; }

        /// <summary>总条数</summary>
        public int Total { get; set; }

        /// <summary>当前页码（从 1 开始）</summary>
        public int PageIndex { get; set; }

        /// <summary>每页条数</summary>
        public int PageSize { get; set; }

        /// <summary>总页数</summary>
        public int PageCount
        {
            get
            {
                if (PageSize <= 0) return 0;
                return (Total + PageSize - 1) / PageSize;
            }
        }

        public PagedResult()
        {
            Items = new System.Collections.Generic.List<T>();
        }

        public PagedResult(System.Collections.Generic.List<T> items, int total, int pageIndex, int pageSize)
        {
            Items = items ?? new System.Collections.Generic.List<T>();
            Total = total;
            PageIndex = pageIndex;
            PageSize = pageSize;
        }
    }
}
