using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

/// <summary>一个可被模型调用的工具：定义（名称/描述/参数 Schema）与实现绑在同一个对象上.</summary>
public interface IChatTool
{
    /// <summary>
    /// 只放宽到 <see cref="AITool"/>：本地工具给 <see cref="AIFunction"/>（能直接调），
    /// 前端工具只能给出声明（实现在浏览器里）。runner 按具体类型分发，不假定可调用。
    /// </summary>
    AITool Definition { get; }

    // 每轮现算：未就绪的工具连名字和描述都不进 prompt，别让模型看见一个它调不动的东西
    bool IsAvailable => true;
}
