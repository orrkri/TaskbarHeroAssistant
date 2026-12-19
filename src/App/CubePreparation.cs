using System;
using System.Drawing;
using System.Threading;

// Runs before autofill; it never submits a recipe or relaxes quality guards.
internal static class CubePreparation
{
    private static readonly Template MenuCorner=new Template("cube_category_menu_corner");
    private static bool MenuOpen(Scene s,Point c) {
        return s.Cube==c && (MenuCorner.Matches(s.Frame,c.X+38,c.Y+308) ||
            s.Frame.Hash(new Rectangle(c.X+38,c.Y+310,10,26))==13168940014394642071UL);
    }
    // 1.4 draws the sword immediately next to the two characters, which
    // can merge into one OCR word. Require the entire icon and label.
    internal static Rectangle? EquipmentRow(Scene s,Point c) {
        if(!MenuOpen(s,c))return null;
        Rectangle row=new Rectangle(c.X+84,c.Y+316,48,18);
        return s.Frame.Hash(row)==13630099675900285603UL ? (Rectangle?)row : null;
    }
    private static bool Ready(GameRobot robot, Scene s,Point c) {
        return s.Cube==c && robot.vision.Synthesis.Matches(s.Frame,c.X+72,c.Y+59) &&
            robot.session.PendingCraft==null && robot.session.PendingCorrosion==null;
    }
    internal static void Configure(GameRobot robot) {
        EnsureEquipment(robot);
        Scene s=robot.See();
        if(!s.Cube.HasValue)throw new RetryableOperationException("正在重新定位魔方。");
        Point c=s.Cube.Value;
        Template legacy=robot.vision.Unchecked;
        Point? choice=WarehouseChoice.DisableTarget(s.Frame,c,legacy);
        if(choice.HasValue) {
            if(!Ready(robot,s,c) || !robot.vision.IsEquipment(s.Frame,c))
                throw new RetryableOperationException("未确认装备类别，不切换来源。");
            for(int i=0;i<9;i++)if(!Recognition.EmptyMaterial(s.Frame,Scene.Material(c,i)))
                throw new RetryableOperationException("魔方包含仓库来源且已有材料，未自动填充或提交。");
            robot.Say("将魔方材料来源切换为仅背包，等待确认。");
            robot.Click(choice.Value,false,delegate {
                Scene fresh=robot.See();
                // The source tooltip covers the sword. Recheck the source
                // itself here, then require the sword again after parking.
                return Ready(robot,fresh,c) &&
                    WarehouseChoice.DisableTarget(fresh.Frame,c,legacy)==choice;
            },beforeMove:false);
        }
        for(int i=0;i<15;i++) {
            s=robot.See();
            if(Ready(robot,s,c)&&robot.vision.IsEquipment(s.Frame,c)&&WarehouseChoice.BackpackOnly(s.Frame,c,legacy))return;
            robot.Wait(100);
        }
        throw new RetryableOperationException("未能确认装备合成和仅背包来源，未自动填充。");
    }
    internal static void EnsureEquipment(GameRobot robot) {
        robot.token.ThrowIfCancellationRequested();
        Scene s=robot.See();
        if(!s.Cube.HasValue)throw new RetryableOperationException("正在重新定位魔方。");
        Point c=s.Cube.Value;
        if(!Ready(robot,s,c))throw new RetryableOperationException("魔方仍有待核对操作，先确认结果。");
        if(robot.vision.IsEquipment(s.Frame,c)) {
            if(MenuOpen(s,c)) {
                robot.Click(new Point(c.X+162,c.Y+291),false,delegate{return Ready(robot,robot.See(),c)&&MenuOpen(robot.See(),c);});
                robot.Wait(150);
                if(MenuOpen(robot.See(),c))throw new RetryableOperationException("正在收起装备菜单。");
            }
            return;
        }
        for(int i=0;i<9;i++)if(!Recognition.EmptyMaterial(s.Frame,Scene.Material(c,i))) {
            robot.ReturnCubeItems();s=robot.See();break;
        }
        for(int i=0;i<9;i++)if(!Recognition.EmptyMaterial(s.Frame,Scene.Material(c,i)))
            throw new RetryableOperationException("魔方物品尚未退回，暂不切换类别。");
        robot.Say("自动配置魔方：将自动填充类别切换为装备。");
        if(!MenuOpen(s,c))robot.Click(new Point(c.X+162,c.Y+291),false,delegate{return Ready(robot,robot.See(),c);},true,null,false);
        robot.Wait(180);s=robot.See();
        Rectangle menu=Rectangle.Intersect(new Rectangle(c.X+18,c.Y+308,170,182),new Rectangle(0,0,s.Frame.W,s.Frame.H));
        Rectangle? label=EquipmentRow(s,c);
        if(!label.HasValue) {
            using(Bitmap crop=s.Frame.Crop(menu))label=CubeMenuText.FindEquipment(crop,robot.token);
            if(label.HasValue)label=new Rectangle(label.Value.X+menu.X,label.Value.Y+menu.Y,label.Value.Width,label.Value.Height);
        }
        if(!label.HasValue) {
            robot.Click(new Point(c.X+162,c.Y+291),false,delegate{return Ready(robot,robot.See(),c);});
            throw new RetryableOperationException("装备菜单尚未读清，重新检查后再配置。");
        }
        Rectangle target=label.Value;
        target.Inflate(3,2);
        if(!s.Frame.Contains(target))throw new RetryableOperationException("装备菜单超出画面，等待完整画面。");
        ulong fingerprint=s.Frame.Hash(target);
        robot.Click(new Point(target.X+target.Width/2,target.Y+target.Height/2),false,delegate{
            Scene fresh=robot.See();return Ready(robot,fresh,c) && fresh.Frame.Hash(target)==fingerprint;
        });
        for(int i=0;i<15;i++) {
            s=robot.See();if(Ready(robot,s,c)&&robot.vision.IsEquipment(s.Frame,c)&&!MenuOpen(s,c)) {
                robot.Say("魔方已切换为装备；接下来核对仓库选项。");return;
            }
            robot.Wait(100);
        }
        throw new RetryableOperationException("装备类别切换尚未确认，未自动填充。");
    }
}
