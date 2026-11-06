using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Migrations;
using System.Linq;
using System.Linq.Expressions;
using Wsy.Domain.Entitys.Base;
using Wsy.Infrastructure.DBUtility;

namespace Wsy.Infrastructure.Repositories
{
    /// <summary>
    /// 泛型仓储基类。把 80% 的重复增删改查收敛到一处，
    /// 专用仓储只需写各自的特有查询。
    /// </summary>
    public class EFBaseRepository<T> where T : EntityBase
    {
        protected readonly WsyContext Db;

        public EFBaseRepository(WsyContext context)
        {
            if (context == null) throw new ArgumentNullException("context");
            Db = context;
        }

        /// <summary>可继续拼条件的查询入口（不跟踪，只读场景更快）。</summary>
        public IQueryable<T> Query()
        {
            return Db.Set<T>().AsQueryable();
        }

        /// <summary>带跟踪的查询，用于要改的场景。</summary>
        public IQueryable<T> QueryTracked()
        {
            return Db.Set<T>().AsQueryable();
        }

        public List<T> GetAll()
        {
            return Db.Set<T>().AsNoTracking().ToList();
        }

        public List<T> Find(Expression<Func<T, bool>> predicate)
        {
            return Db.Set<T>().AsNoTracking().Where(predicate).ToList();
        }

        public T GetById(int id)
        {
            return Db.Set<T>().Find(id);
        }

        public T FirstOrDefault(Expression<Func<T, bool>> predicate)
        {
            return Db.Set<T>().AsNoTracking().FirstOrDefault(predicate);
        }

        public bool Exists(Expression<Func<T, bool>> predicate)
        {
            return Db.Set<T>().AsNoTracking().Any(predicate);
        }

        public int Count(Expression<Func<T, bool>> predicate = null)
        {
            return predicate == null
                ? Db.Set<T>().Count()
                : Db.Set<T>().Count(predicate);
        }

        public void Insert(T entity)
        {
            Db.Set<T>().Add(entity);
        }

        public void InsertRange(IEnumerable<T> entities)
        {
            Db.Set<T>().AddRange(entities);
        }

        public void Update(T entity)
        {
            // 实体若未被跟踪，挂上并标记为已修改
            var entry = Db.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                Db.Set<T>().Attach(entity);
                entry.State = EntityState.Modified;
            }
        }

        public void Delete(T entity)
        {
            var entry = Db.Entry(entity);
            if (entry.State == EntityState.Detached)
            {
                Db.Set<T>().Attach(entity);
            }
            Db.Set<T>().Remove(entity);
        }

        public void DeleteById(int id)
        {
            var entity = Db.Set<T>().Find(id);
            if (entity != null) Db.Set<T>().Remove(entity);
        }

        public void DeleteWhere(Expression<Func<T, bool>> predicate)
        {
            var list = Db.Set<T>().Where(predicate).ToList();
            Db.Set<T>().RemoveRange(list);
        }

        /// <summary>统一提交。返回受影响行数。</summary>
        public int SaveChanges()
        {
            return Db.SaveChanges();
        }
    }
}
