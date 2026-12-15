TRT基本框架
1. 刀路工序生成方向
 1.1 刀路信息基于APT刀轨格式,通过NX后处理器生成的刀轨数据,结合TRT基本框架,实现对刀轨数据的解析、处理和可视化.
 1.2 刀路工序ui界面在NX中使用NX的原生界面.
 1.3 TRT和NX均可修改编辑刀路，例如:"选择几何体,选择平面,选择切削区域,进刀方向等."
 1.4 TRT的刀路工序模板类似与NX的原生工序模板.
2. 刀具库
 2.1 刀具库可支持在本地和云端两种方式存放
 2.2 刀具库内的刀具不只是保存刀具信息,还附带加工参数等信息,例如:"转速,进给,线速度,每齿进给",等重要加工信息.
 2.3 刀具库可直接添加刀槽，在TRT中调用刀具库刀具也一定在NX中生成刀具对应的刀槽
3. 与NX共生
 3.1 TRT中可以直接创建和选择WORKPIECE和MCS坐标系,但MCS的修改只能在NX内部完成,TRT不参与MCS的修改.WORKPIECE则可以在TRT和NX中修改.
4. 主线：创造属于我们自己的新工序
 4.1 目标：把 TRT 的自定义刀轨做成「NX 原生工序类型」——出现在「创建工序」列表里，有自己的对话框和参数，能重新生成刀路。
      参照：SolidCAM 的 iMachining for NX（用西门子官方 API 集成，界面像 NX 原生工序）。
 4.2 已查到的 NX 机制（NX 2606 自带资料，2026-12-14）：
   · UDOP（User Defined Operation）：「MILL_USER」工序 + 「CAM API 退出名（CAM API Exit Name）」填一个环境变量名，
     该环境变量指向自己的 DLL
   · 入口函数：udop(string)，purpose 有两种：
       UF_UDOP_USER_PARAMS —— 让用户改参数（可弹自己的界面）
       UF_UDOP_GENERATE    —— 生成刀路
   · 刀路用 UF Path API 写：Ufs.Path.InitToolPath / CreateLinearMotion / CreateCircularMotion / EndToolPath
   · 参数存工序：attribute（uf_attr）或用户定义对象（uf_udobj）
   · 官方示例：UGOPEN\SampleNXOpenApplications\DotNet\CAM\create_UDOP.cs
     头文件  ：UGOPEN\uf_udop.h
   · 管理 API：NXOpen.CAM.MillUserDefined / MillUserDefinedBuilder（退出名 UserDefinedOprBuilder.EnvVarName）
   · 要让工序类型出现在「创建工序」列表：靠模板部件（MACH\resource\template_part）里加/改模板
 4.3 现状对比：TRT 现在是「算点 → 写 CLSF → uf.Clsf.Import」——导入出来的哑工序，参数不存、不能重生成。
 4.4 目的不是复刻 iMachining，是研究「NX 如何接纳一个新工序类型」，以后用它承载 TRT 自己的策略。
5. 搅拌头（焊接）刀具
 5.1 类型：NX 实体刀具（创建刀具 类型=探测、子类型=GENERIC）；模型只放实体几何。
 5.2 模型：设计师给的 STEP（铣焊一体搅拌头）→ 导入成 .prt 放 TRT\\Document\\Step\\。
 5.3 跟踪点：TP_0 = 刀尖（刀轨按它对齐）；跟踪点在 API 里只能 FindObject 取。
 5.4 TRT 工具库新类型「搅拌头」字段：轴肩直径、搅拌针直径、搅拌针长度、总长、倾角；
     工艺：转速、焊速、下压量、停留时间。
 5.5 算法要参考工具生成刀路：搅拌针长度 ↔ 下扎深度、轴肩直径 ↔ 步距（只当默认值+校验；
     用户点选/手输优先）。
6. 新工序的输入方式（2026-12-15 提出，待细化）
 6.1 刀路来源三种：曲线（边/曲线）、面（面）、点位数据（只有 XYZ，不带进给）；曲线/面由用户从模型上选，不由 TRT 生成；进给/转速单独设不重复；
     点位数据用三个文本框分别输入 X / Y / Z，为绝对值（所选 MCS 下的坐标）。
 6.2 切削深度：选模型上的点位取深度（MasterCAM 式）= 该点的 Z（相对 MCS），多个点组成「切削层」集合；
     多层深度绝对/增量两种都要（绝对=相对 MCS 的 Z）。
 6.3 切削方式要像 NX 原生：跟随部件/跟随周边/轮廓/往复/单向/摆线/同心往复 都要有。
修改日期2026-12.01（2026-12-14 补第 4 节；2026-12-15 补第 5、6 节）
