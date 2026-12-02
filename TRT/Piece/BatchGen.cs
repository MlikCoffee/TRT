// 批处理测试 journal：由 run_journal.exe -nx 调用，验证批处理模式能否生成刀路。
//
// 用法:
//   run_journal.exe -nx BatchGen.cs -args "<部件路径>" "<日志输出路径>"
//
// 注意：批处理里没有 UI，不能用 NXMessageBox，结果写到文件。
using System;
using System.IO;
using System.Text;
using NXOpen;
using NXOpen.CAM;
using NXOpen.UF;

public class BatchGen
{
    public static void Main(string[] args)
    {
        string partPath = args.Length > 0 ? args[0] : "";
        string logPath = args.Length > 1 ? args[1] : @"E:\APP\TRTrajectory\TRT1\TRT\Piece\batch_result.txt";

        StringBuilder sb = new StringBuilder();
        try
        {
            Run(partPath, sb);
        }
        catch (Exception ex)
        {
            sb.AppendLine("!!! 异常: " + ex.ToString());
        }

        try { File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8); } catch { }
    }

    private static void Run(string partPath, StringBuilder sb)
    {
        Session session = Session.GetSession();
        sb.AppendLine("会话已建立");

        // ---- 初始化 CAM 会话 ----
        try
        {
            UFSession uf = UFSession.GetUFSession();
            uf.Cam.InitSession();
            bool ready = false;
            try { uf.Cam.IsSessionInitialized(out ready); } catch { }
            sb.AppendLine("CAM 会话初始化: " + ready);
        }
        catch (Exception ex)
        {
            sb.AppendLine("CAM 会话初始化失败: " + ex.Message);
        }

        // ---- 打开部件 ----
        Part part;
        if (!string.IsNullOrEmpty(partPath))
        {
            part = (Part)session.Parts.OpenBaseDisplay(partPath, out _);
            sb.AppendLine("已打开: " + part.Name);
        }
        else
        {
            part = session.Parts.Work;
            if (part == null) { sb.AppendLine("没有指定部件且无工作部件"); return; }
            sb.AppendLine("使用工作部件: " + part.Name);
        }

        CAMSetup setup = part.CAMSetup;
        if (setup == null) { sb.AppendLine("没有 CAM 设置"); return; }

        // ---- 选父组 ----
        NCGroup program = null, millMethod = null, tool = null, geom = null;
        foreach (object o in setup.CAMGroupCollection)
        {
            NCGroup g = o as NCGroup;
            if (g == null) continue;
            string nm = g.Name == null ? "" : g.Name;
            string up = nm.ToUpperInvariant();

            if (g is NXOpen.CAM.Tool)
            {
                if (tool == null) tool = g;
            }
            else if (g is Method)
            {
                if (millMethod == null && up.Contains("MILL")) millMethod = g;
            }
            else
            {
                if (geom == null && up.Contains("WORKPIECE")) geom = g;
                if (program == null && (up == "PROGRAM" || up == "NC_PROGRAM")) program = g;
            }
        }

        sb.AppendLine("父组: P=" + Nm(program) + " M=" + Nm(millMethod) + " T=" + Nm(tool) + " G=" + Nm(geom));

        if (tool == null || geom == null)
        {
            sb.AppendLine("缺少刀具或几何组，终止");
            return;
        }

        // ---- 创建工序 ----
        NXOpen.CAM.Operation newOp;
        try
        {
            newOp = setup.CAMOperationCollection.Create(
                program, millMethod, tool, geom,
                "mill_contour", "CAVITY_MILL",
                NXOpen.CAM.OperationCollection.UseDefaultName.False,
                "TRT_BATCH");
            sb.AppendLine("创建成功: " + newOp.Name + " (" + newOp.GetType().Name + ")");
        }
        catch (Exception ex)
        {
            sb.AppendLine("创建失败: " + ex.Message);
            return;
        }

        // ---- 生成刀路 ----
        try
        {
            setup.GenerateToolPath(new CAMObject[] { newOp });
            sb.AppendLine("GenerateToolPath 已调用");
        }
        catch (Exception ex)
        {
            sb.AppendLine("生成异常: " + ex.Message);
        }

        // ---- 结果 ----
        int moves = 0;
        try { foreach (var _ in newOp.CAMMoveCollection) moves++; } catch { }

        double len = -1, cut = -1, time = -1;
        try { len = newOp.GetToolpathLength(); } catch { }
        try { cut = newOp.GetToolpathCuttingLength(); } catch { }
        try { time = newOp.GetToolpathTime(); } catch { }

        sb.AppendLine("刀轨点数: " + moves);
        sb.AppendLine("刀轨总长: " + len + "  切削长度: " + cut);
        sb.AppendLine("加工时间: " + time);
        sb.AppendLine("工序状态: " + newOp.GetStatus());
        sb.AppendLine(moves > 0 || len > 0 ? ">>> 成功，批处理能生成刀路" : ">>> 失败，刀路为空");
    }

    private static string Nm(NCGroup g)
    {
        if (g == null) return "(null)";
        return string.IsNullOrEmpty(g.Name) ? "(空)" : g.Name;
    }
}
