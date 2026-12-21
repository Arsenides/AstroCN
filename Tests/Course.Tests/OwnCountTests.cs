using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2.Components.Actions;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests the skills a Times goal counts on their own event (<see cref="Queue.OwnCounts"/>): joining a component's
    /// event counts one time done each time the game raises it, and the component's "action performed" reports don't
    /// count as well. The components are the game's own types, made empty, and their events raised as the game would.
    /// </summary>
    public sealed class OwnCountTests
    {
        // Raises every event that has a handler on the component, with empty arguments. The event's field is read with
        // a compiled expression: FieldInfo.GetValue crashes the runtime on a field of a generic base type (Artisan's
        // RecipeCreated) of an object made empty.
        static void RaiseJoined(object component)
        {
            for (Type? t = component.GetType(); t != null; t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                    ParameterExpression it = Expression.Parameter(typeof(object));
                    var read = Expression.Lambda<Func<object, object?>>(
                        Expression.Convert(Expression.Field(Expression.Convert(it, t), f), typeof(object)), it).Compile();
                    if (read(component) is Delegate d) d.DynamicInvoke(new object?[d.Method.GetParameters().Length]);
                }
        }

        [Fact]
        public void Each_skill_counts_once_each_time_the_game_raises_its_event()
        {
            var counted = new List<string>();
            foreach (var own in Queue.OwnCounts)
            {
                object component = RuntimeHelpers.GetUninitializedObject(own.Component);
                int times = 0;
                own.Join(component, () => times++);

                RaiseJoined(component);
                RaiseJoined(component);

                counted.Add($"{own.Component.Name}: {times}");
            }

            Assert.All(counted, c => Assert.EndsWith(": 2", c));
        }

        [Fact]
        public void A_report_from_a_skill_that_counts_on_its_own_event_does_not_count_too()
        {
            foreach (var own in Queue.OwnCounts)
                Assert.False(Queue.CountsAsDone(own.Component, new ActionPerformedEventArgs(false)), own.Component.Name);
        }
    }
}
