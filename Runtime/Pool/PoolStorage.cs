using System.Collections.Generic;

namespace FinkFramework.Runtime.Pool
{
    /// <summary>
    /// 方便使用里氏替换原则 来记录PoolStorage
    /// </summary>
    public abstract class BasePoolStorage { }
    /// <summary>
    /// 用于存储 数据结构类 或 逻辑类 （即不继承Mono）的容器类
    /// </summary>
    /// <typeparam name="T">存储的类型</typeparam>
    public class PoolStorage<T> : BasePoolStorage where T : class
    {
        public readonly Queue<T> poolObjs = new();
    }
}