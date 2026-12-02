// NX 内部 journal v3：型腔铣创建工作工序并生成刀路
//
// v3 改动（关键）：
//   父组不再直接照抄第一个工序 —— 若它挂在 NONE 组上就没刀具，
//   没刀具必然空刀路。改为自动挑选：
//     Tool     → 部件里第一把真实刀具
//     Geometry → 名为 WORKPIECE 的几何组
//     Method   → 第一个方法组
//     Program  → 第一个程序组
//
// 用法：NX 菜单 → 工具 → 日志 → 播放 → 选本文件
using System;
using NXOpen;
using NXOpen.CAM;

public class TrToolpath
{
    private const string TypeName = "mill_contour";
    private const string SubtypeName = "CAVITY_MILL";
    private const string OpName = "TRT_CAVITY";

    public static void Main()
    {
        try { Run(); }
        catch (Exception ex) { Msg("TRT 错误", ex.ToString()); }
    }

    private static void Run()
    {
        Session session = Session.GetSession();
        Part work = session.Parts.Work;

        if (work == null) { Msg("TRT 提示", "请先打开一个部件"); return; }

        CAMSetup setup = work.CAMSetup;
        if (setup == null) { Msg("TRT 提示", "部件 [" + work.Name + "] 没有 CAM 设置"); return; }

        // ---- 1. 自动挑选父组 ----
        NCGroup program = null;
        NCGroup method = null;
        NCGroup tool = null;
        NCGroup geom = null;

        string allGroups = "";
        int groupCount = 0;

        foreach (object o in setup.CAMGroupCollection)
        {
            NCGroup g = o as NCGroup;
            if (g == null) continue;

            groupCount++;
            string cls = g.GetType().Name;
            string nm = g.Name == null ? "" : g.Name;
            allGroups += "  [" + cls + "] " + nm + "\r\n";

            if (g is NXOpen.CAM.Tool)
            {
                if (tool == null) tool = g;
            }
            else if (g is Method)
            {
                if (method == null) method = g;
            }
            else
            {
                string up = nm.ToUpperInvariant();
                if (geom == null && up.IndexOf("WORKPIECE") >= 0) geom = g;
                if (program == null && (up == "PROGRAM" || up == "NC_PROGRAM")) program = g;
            }
        }

        // 兜底：从第一个工序继承
        NXOpen.CAM.Operation src = null;
        foreach (object o in setup.CAMOperationCollection)
        {
            NXOpen.CAM.Operation op = o as NXOpen.CAM.Operation;
            if (op != null) { src = op; break; }
        }
        if (src == null) { Msg("TRT 提示", "部件里没有任何工序，无法继承父组"); return; }

        if (program == null) program = src.ParentProgramOrder;
        if (method == null) method = src.ParentMachineMethod;
        if (tool == null) tool = src.ParentMachineTool;
        if (geom == null) geom = src.ParentGeometry;

        Msg("TRT 部件",
            "部件: " + work.Name + "\r\n" +
            "组数量: " + groupCount.ToString() + "\r\n\r\n" +
            "已打开的组:\r\n" + allGroups);

        Msg("TRT 选定父组",
            "Program  = " + NameOf(program) + "\r\n" +
            "Method   = " + NameOf(method) + "\r\n" +
            "Tool     = " + NameOf(tool) + "\r\n" +
            "Geometry = " + NameOf(geom) + "\r\n\r\n" +
            (NameOf(tool) == "NONE" || NameOf(tool) == "(null)"
                ? "⚠ 没有找到真实刀具，刀路很可能还是空的"
                : "刀具已找到"));

        // ---- 2. 创建工序 ----
        NXOpen.CAM.Operation newOp;
        try
        {
            newOp = setup.CAMOperationCollection.Create(
                program, method, tool, geom,
                TypeName, SubtypeName,
                NXOpen.CAM.OperationCollection.UseDefaultName.False,
                OpName);
        }
        catch (Exception ex)
        {
            Msg("TRT 创建失败", ex.Message + "\r\n\r\ntype=" + TypeName + "  subtype=" + SubtypeName);
            return;
        }

        // ---- 3. 生成刀路 ----
        string genResult;
        try
        {
            setup.GenerateToolPath(new CAMObject[] { newOp });
            genResult = "GenerateToolPath 正常返回";
        }
        catch (Exception ex) { genResult = "异常: " + ex.Message; }

        // ---- 4. 统计刀轨点数 ----
        int moves = 0;
        string moveErr = "";
        try
        {
            foreach (var m in newOp.CAMMoveCollection) { moves++; }
        }
        catch (Exception ex) { moveErr = " (" + ex.Message + ")"; }

        Msg("TRT 生成结果",
            "工序: " + newOp.Name + "\r\n" +
            "刀具继承: " + NameOf(newOp.ParentMachineTool) + "\r\n" +
            "几何继承: " + NameOf(newOp.ParentGeometry) + "\r\n\r\n" +
            genResult + "\r\n" +
            "刀轨点数: " + moves.ToString() + moveErr + "\r\n" +
            "工序状态: " + newOp.GetStatus().ToString() + "\r\n\r\n" +
            (moves > 0 ? "✅ 刀路已生成" : "❌ 刀路为空"));
    }

    private static string NameOf(NCGroup g)
    {
        if (g == null) return "(null)";
        string n = g.Name;
        return string.IsNullOrEmpty(n) ? "(空)" : n;
    }

    private static void Msg(string title, string text)
    {
        NXOpen.UI.GetUI().NXMessageBox.Show(title, NXMessageBox.DialogType.Information, text);
    }

    public static int GetUnloadOption(string arg)
    {
        return System.Convert.ToInt32(Session.LibraryUnloadOption.Immediately);
    }
}
