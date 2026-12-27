# -*- coding: utf-8 -*-
"""
给模板部件里的 MILL_USER 工序设「图标 / 工具提示」属性（NX 帮助说的 CAM_ICON 等）。

用法：打开模板部件 TRT.prt（当前工作部件）→ NX 文件 → 执行 → NX Open → 选这个 .py → 保存部件
然后重启 NX → 创建工序 → 类型选 TRT → 悬停在子类型上看图标/提示。

NX 帮助列出的属性（都是字符串属性）：
    CAM_ICON     图标位图（24/32/48 像素）
    CAM_TOOLTIP  工具提示标题（≤132 字符）
    CAM_PICTURE  工具提示图片（250×200）
    CAM_TEXT / CAM_TEXT2 / CAM_TEXT3  工具提示说明三段（每段 ≤132 字符）

⚠️ 图标路径是绝对路径 —— 项目目录挪了要重设。
"""

import traceback
import NXOpen
import NXOpen.CAM

ICON = r"E:\APP\TRTrajectory\TRT1\TRT\Icon\trt_cam_48.png"
DISPLAY_NAME = "FULL-FEATURED_MACHINING"
TOOLTIP = DISPLAY_NAME
TEXT1 = "全功能加工：刀路由 TRT 的 udop 程序生成。"
TEXT2 = "参数存在工序属性里，重新生成时读出来。"
TEXT3 = ""


def to_list(coll):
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

    try:
        p("当前部件: " + work.FullPath)
    except Exception:
        p("当前部件: %s" % work.Name)

    setup = work.CAMSetup
    if setup is None:
        p("[失败] 当前部件没有 CAMSetup")
        return

    ops = to_list(setup.CAMOperationCollection)
    targets = []
    for o in ops:
        try:
            nm = o.Name or ""
            if "MILL_USER" in nm.upper() or type(o).__name__ == "MillUserDefined":
                targets.append(o)
        except Exception:
            pass

    if not targets:
        p("[失败] 没找到 MILL_USER 工序")
        for o in ops:
            try:
                p("    %-20s %s" % (o.Name, type(o).__name__))
            except Exception:
                pass
        return

    for t in targets:
        p("工序: %s (%s)" % (t.Name, type(t).__name__))
        try:
            t.UserName = DISPLAY_NAME
            p("  [成功] UserName = %s" % t.UserName)
        except Exception as e:
            p("  [失败] UserName: %s" % e)
        for title, value in (("CAM_ICON", ICON), ("CAM_TOOLTIP", TOOLTIP),
                             ("CAM_TEXT", TEXT1), ("CAM_TEXT2", TEXT2),
                             ("CAM_TEXT3", TEXT3)):
            try:
                t.SetAttribute(title, value)
                p("  [成功] %s = %s" % (title, value))
            except Exception as e:
                p("  [失败] %s: %s" % (title, e))
        try:
            p("  读回: Name=%s UserName=%s CAM_TOOLTIP=%s" % (t.Name, t.UserName, t.GetStringAttribute("CAM_TOOLTIP")))
            p("  读回: CAM_ICON=%s" % t.GetStringAttribute("CAM_ICON"))
        except Exception as e:
            p("  [提示] 读回失败: %s" % e)

    p("=== 完毕（记得保存部件）===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
