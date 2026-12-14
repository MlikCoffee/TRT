# -*- coding: utf-8 -*-
"""
在 NX 里用 NXOpen API 直接创建 MILL_USER（用户定义铣）工序，并设 CAM API 退出名 = TRT_UDOP。

为什么：NX 2606 的「创建工序」对话框里找不到「铣削用户定义 / Mill User-Defined」子类型，
        但 NXOpen 里这个工序类型还在（OperationCollection.CreateMillUserDefinedBuilder）。
        所以绕过对话框，用 API 建。

运行方式（在 NX 里）：
    文件 → 执行 → NX Open → 选这个 .py
    （或 工具 → 执行 → NX Open）

结果会打印在 NX 的「信息窗口」(Listing Window) 里。
"""

import traceback

import NXOpen
import NXOpen.CAM


EXIT_NAME = "TRT_UDOP"        # 环境变量名（值 = DLL 路径，我们已设好）
OP_NAME = "TRT_MILL_USER"     # 新工序的名字




def to_list(coll):
    """NX 的集合对象转成 python list（兼容多种方式）"""
    try:
        return list(coll)
    except Exception:
        pass
    for m in ("ToArray", "GetContents"):
        try:
            r = getattr(coll, m)()
            if r is not None:
                return list(r)
        except Exception:
            pass
    return []


def main():
    session = NXOpen.Session.GetSession()
    lw = session.ListingWindow
    lw.Open()

    def p(s):
        try:
            lw.WriteLine(str(s))
        except Exception:
            print(s)

    work = session.Parts.Work
    if work is None:
        p("[失败] 没有打开的部件")
        return

    setup = work.CAMSetup
    if setup is None:
        p("[失败] 当前部件没有 CAMSetup")
        return

    coll = setup.CAMOperationCollection
    groups = to_list(setup.CAMGroupCollection)

    # ---------- 1. 找父组 ----------
    p("=== 组清单 ===")
    program = method = tool = geom = None
    for g in groups:
        try:
            tname = type(g).__name__
            nm = g.Name or ""
        except Exception:
            continue

        p("  %-22s %s" % (tname, nm))

        if program is None and tname == "NCGroup" and ("PROGRAM" in nm.upper() or nm == "B05"):
            program = g
        if method is None and tname == "Method":
            method = g
        if tool is None and tname == "Tool":
            tool = g
        if geom is None and "WORKPIECE" in nm.upper():
            geom = g

    # 没找到 PROGRAM 就用第一个普通 NCGroup（TRT 主程序也是这么兜底的）
    if program is None:
        for g in groups:
            if type(g).__name__ == "NCGroup":
                program = g
                break

    p("父组: program=%s method=%s tool=%s geom=%s" % (
        getattr(program, "Name", None), getattr(method, "Name", None),
        getattr(tool, "Name", None), getattr(geom, "Name", None)))

    if program is None or method is None or tool is None or geom is None:
        p("[失败] 有父组是 None，不能建工序")
        return

    # ---------- 2. 试几种 typeName / subtypeName 组合 ----------
    attempts = [
        # ★ 2026-12-14 实测确认：MILL_USER 在 generic_motion（通用运动）模板下
        ("generic_motion", "MILL_USER"),
        ("mill_planar", "MILL_USER"),
        ("mill_contour", "MILL_USER"),
        ("mill_multi-axis", "MILL_USER"),
        ("mill_multi_axis", "MILL_USER"),
        ("mill_planar", "MILL_USER_DEFINED"),
        ("mill_contour", "MILL_USER_DEFINED"),
    ]

    op = None
    for (tn, st) in attempts:
        try:
            op = coll.Create(
                program, method, tool, geom,
                tn, st,
                NXOpen.CAM.OperationCollection.UseDefaultName.FalseValue,
                OP_NAME)

            p("[成功] 创建工序: %s  type=%s subtype=%s" % (op.Name, tn, st))
            break
        except Exception as e:
            p("[失败] type=%s subtype=%s : %s" % (tn, st, e))
            op = None

    if op is None:
        # 兜底：用 builder（param=None）直接建一条用户定义工序
        p("[提示] Create 全部失败，试 CreateMillUserDefinedBuilder(None) ...")
        try:
            b0 = coll.CreateMillUserDefinedBuilder(None)
            try:
                b0.EnvVarName = EXIT_NAME
            except Exception:
                b0.SetEnvVarName(EXIT_NAME)
            res0 = b0.Commit()
            b0.Destroy()
            if res0 is not None:
                op = res0
                p("[成功] builder(None) 建出: %s" % op.Name)
        except Exception as e:
            p("[失败] builder(None): %s" % e)

    if op is None:
        p("[失败] 全部组合都建不出来 —— 说明 MILL_USER 模板不在模板部件里")
        return

    # ---------- 3. 设 CAM API 退出名 + 「使用选定刀具」 ----------
    try:
        b = coll.CreateMillUserDefinedBuilder(op)
        try:
            b.EnvVarName = EXIT_NAME
        except Exception:
            b.SetEnvVarName(EXIT_NAME)

        # 第 1 步：让它像原生工序一样「选刀具」
        try:
            b.SelectToolFlag = True
        except Exception as e:
            p("[提示] SelectToolFlag 设置失败: %s" % e)

        res = b.Commit()
        b.Destroy()
        if res is not None:
            op = res
        p("[成功] CAM API 退出名 = %s   Use Selected Tool = True" % EXIT_NAME)
    except Exception as e:
        p("[失败] 设 EnvVarName: %s" % e)
        p(traceback.format_exc())

    # ---------- 3.5 进给率 / 转速（UF 参数，跟 TRT 一样） ----------
    try:
        import NXOpen.UF
        uf = NXOpen.UF.UFSession.GetUFSession()
        tag = op.Tag
        uf.Param.SetDoubleValue(tag, NXOpen.UF.UFConstants.UF_PARAM_FEED_CUT, 1000.0)
        uf.Param.SetDoubleValue(tag, NXOpen.UF.UFConstants.UF_PARAM_SPINDLE_RPM, 3000.0)
        try:
            uf.Param.SetDoubleValue(tag, NXOpen.UF.UFConstants.UF_PARAM_SPINDLE_RPM_TOG, 1.0)
        except Exception:
            pass
        p("[成功] 进给=1000 转速=3000 已写入")
    except Exception as e:
        p("[失败] 设进给/转速: %s" % e)
        p(traceback.format_exc())

    # ---------- 4. 生成刀路 ----------
    try:
        setup.GenerateToolPath([op])
        p("[成功] GenerateToolPath 已调用")
    except Exception as e:
        p("[失败] 生成刀路: %s" % e)
        p(traceback.format_exc())

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
