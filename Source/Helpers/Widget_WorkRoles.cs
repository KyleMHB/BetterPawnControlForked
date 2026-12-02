using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace BetterPawnControlForked
{
    /// <summary>
    /// EPrime's WorkRoles owns work priorities for pawns that have roles: it drops SetPriority calls
    /// for them. For those pawns BPC work presets save and restore the pawn's role list instead,
    /// stored as plain text so a save never depends on WorkRoles types.
    /// </summary>
    internal static class Widget_WorkRoles
    {
        internal const string MainTabType = "WorkRoles.UI.MainTabWindow_WorkRoles";

        private static readonly Type StoreType = AccessTools.TypeByName("WorkRoles.RoleStore");
        private static readonly Type AssignmentType = AccessTools.TypeByName("WorkRoles.RoleAssignment");
        private static readonly Type CommandsType = AccessTools.TypeByName("WorkRoles.RoleCommands");

        private static readonly PropertyInfo CurrentProperty = StoreType == null ? null : AccessTools.Property(StoreType, "Current");
        private static readonly MethodInfo IsManagedMethod = StoreType == null ? null : AccessTools.Method(StoreType, "IsManaged", new[] { typeof(Pawn) });
        private static readonly FieldInfo PawnSetsField = StoreType == null ? null : AccessTools.Field(StoreType, "pawnSets");
        private static readonly FieldInfo RoleIdField = AssignmentType == null ? null : AccessTools.Field(AssignmentType, "roleId");
        private static readonly FieldInfo StateField = AssignmentType == null ? null : AccessTools.Field(AssignmentType, "state");
        private static readonly FieldInfo PinnedField = AssignmentType == null ? null : AccessTools.Field(AssignmentType, "pinned");
        private static readonly MethodInfo PasteMethod = CommandsType == null || AssignmentType == null
            ? null
            : AccessTools.Method(CommandsType, "PasteRoleSet", new[] { typeof(Pawn), typeof(List<>).MakeGenericType(AssignmentType) });

        private static bool failureLogged;

        internal static bool Available =>
            CurrentProperty != null && IsManagedMethod != null && PawnSetsField != null
            && RoleIdField != null && StateField != null && PinnedField != null && PasteMethod != null;

        private static object Store => Available ? CurrentProperty.GetValue(null) : null;

        internal static bool IsManaged(Pawn pawn)
        {
            object store = Store;
            if (store == null || pawn == null)
            {
                return false;
            }

            try
            {
                return (bool)IsManagedMethod.Invoke(store, new object[] { pawn });
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>The pawn's roles as "roleId:state:pinned;..."; empty when the pawn has none, null when WorkRoles is absent.</summary>
        internal static string GetRoles(Pawn pawn)
        {
            object store = Store;
            if (store == null || pawn == null)
            {
                return null;
            }

            try
            {
                if (!(bool)IsManagedMethod.Invoke(store, new object[] { pawn }))
                {
                    return string.Empty;
                }

                var pawnSets = PawnSetsField.GetValue(store) as IDictionary;
                object roleSet = pawnSets?[pawn];
                var assignments = roleSet == null ? null : AccessTools.Field(roleSet.GetType(), "assignments")?.GetValue(roleSet) as IEnumerable;
                if (assignments == null)
                {
                    return string.Empty;
                }

                return string.Join(";", assignments.Cast<object>().Where(item => item != null).Select(item =>
                    (int)RoleIdField.GetValue(item) + ":" + Convert.ToInt32(StateField.GetValue(item)) + ":" + ((bool)PinnedField.GetValue(item) ? 1 : 0)));
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return null;
            }
        }

        /// <summary>Gives the pawn the saved roles; an empty list hands its priorities back to the game.</summary>
        internal static void SetRoles(Pawn pawn, string roles)
        {
            if (roles == null || pawn == null || Store == null)
            {
                return;
            }

            try
            {
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(AssignmentType));
                foreach (string entry in roles.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = entry.Split(':');
                    if (parts.Length < 3 || !int.TryParse(parts[0], out int roleId) || !int.TryParse(parts[1], out int state))
                    {
                        continue;
                    }

                    object assignment = Activator.CreateInstance(AssignmentType);
                    RoleIdField.SetValue(assignment, roleId);
                    StateField.SetValue(assignment, Enum.ToObject(StateField.FieldType, state));
                    PinnedField.SetValue(assignment, parts[2] == "1");
                    list.Add(assignment);
                }

                PasteMethod.Invoke(null, new object[] { pawn, list });
            }
            catch (Exception exception)
            {
                LogOnce(exception);
            }
        }

        private static void LogOnce(Exception exception)
        {
            if (failureLogged)
            {
                return;
            }

            failureLogged = true;
            Log.Warning("[BPC] WorkRoles roles could not be read or restored; work presets keep priorities only. " + exception.GetBaseException().Message);
        }
    }
}
