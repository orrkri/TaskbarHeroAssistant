using System;
using System.Drawing;
using System.Threading;

// Runs before autofill; it never submits a recipe or relaxes quality guards.
internal static class CubePreparation
{
    private static readonly Template MenuCorner=new Template("cube_category_menu_corner");
    private static bool MenuOpen(Scene s,Point c) {return s.Cube==c && MenuCorner.Matches(s.Frame,c.X+38,c.Y+308);}
    private static bool Ready(GameRobot robot, Scene s,Point c) {
        return s.Cube==c && robot.vision.Synthesis.Matches(s.Frame,c.X+72,c.Y+59) &&
            robot.session.PendingCraft==null && robot.session.PendingCorrosion==null;
    }
    internal static void Configure(GameRobot robot) {
        EnsureEquipment(robot);
        Scene s=robot.See();Point c=s.Cube.Value;
        Rectangle choice=new Rectangle(c.X+47,c.Y+322,robot.vision.Unchecked.P.W,robot.vision.Unchecked.P.H);
        if(WarehouseChoice.IsChecked(s.Frame,choice)) {
            robot.Say("自动关闭包含仓库物品，合成仅使用背包。");
            robot.Click(new Point(choice.X+choice.Width/2,choice.Y+choice.Height/2),false,delegate {
                Scene fresh=robot.See();return Ready(robot,fresh,c)&&WarehouseChoice.IsChecked(fresh.Frame,choice);
            });
        }
        for(int i=0;i<15;i++) {
            s=robot.See();
            if(Ready(robot,s,c)&&robot.vision.IsEquipment(s.Frame,c)&&robot.vision.Unchecked.Matches(s.Frame,choice.X,choice.Y))return;
            robot.Wait(100);
        }
        throw new RetryableOperationException("装备类别或仓库选项尚未确认，未自动填充。");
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
        Rectangle? label;
        using(Bitmap crop=s.Frame.Crop(menu))label=CubeMenuText.FindEquipment(crop,robot.token);
        if(!label.HasValue) {
            robot.Click(new Point(c.X+162,c.Y+291),false,delegate{return Ready(robot,robot.See(),c);});
            throw new RetryableOperationException("装备菜单尚未读清，重新检查后再配置。");
        }
        Rectangle target=label.Value;target.Offset(menu.Location);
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
