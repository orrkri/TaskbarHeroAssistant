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
    internal static bool EquipmentReady(GameRobot robot, Scene s, Point c) {
        return Ready(robot,s,c) && !CubeModeMenu.IsOpen(s) && !MenuOpen(s,c) &&
            robot.vision.IsEquipment(s.Frame,c) && WarehouseChoice.BackpackOnly(s.Frame,c,robot.vision.Unchecked);
    }
    // The silver ingot is 9 rows of doubled pixels. Exclude the background
    // outside its outline: it changes on hover and again when slots fill.
    private static readonly int[] IngotLeft={4,3,2,1,1,0,0,1,3};
    private static readonly int[] IngotRight={7,8,9,9,9,8,7,6,5};
    private static ulong IngotHash(Pixels frame,Point c,int rows) {
        ulong hash=0;
        for(int i=0;i<rows;i++) {
            Rectangle strip=new Rectangle(c.X+48+2*IngotLeft[i],c.Y+283+2*i,2*(IngotRight[i]-IngotLeft[i]),2);
            hash=unchecked(hash*31+frame.Hash(strip));
        }
        return hash;
    }
    internal static bool IsMaterialIcon(Pixels frame,Point c) {
        // The normal and bright variants recolour the same ingot silhouette.
        ulong icon=IngotHash(frame,c,9);
        return icon==9508339559880415675UL || icon==15842236932861174767UL;
    }
    private static bool IngotUnderTooltip(Pixels frame,Point c) {
        ulong top=IngotHash(frame,c,3);
        return top==5976810532398891027UL || top==3740041022284210803UL;
    }
    private static bool MaterialRow(Scene s,Point c) {
        if(!MenuOpen(s,c))return false;
        ulong row=s.Frame.Hash(new Rectangle(c.X+84,c.Y+342,48,18));
        // Unselected and hovered versions of the entire silver icon and 材料 label.
        return row==2192868673645409011UL || row==12491851745656129752UL;
    }
    internal static bool MaterialReady(GameRobot robot,Scene s,Point c) {
        return s!=null && s.Cube==c && robot.vision.Synthesis.Matches(s.Frame,c.X+72,c.Y+59) &&
            !CubeModeMenu.IsOpen(s) && !MenuOpen(s,c) && IsMaterialIcon(s.Frame,c) &&
            WarehouseChoice.DisableTarget(s.Frame,c,robot.vision.Unchecked)==new Point(c.X+66,c.Y+329);
    }
    private static void Require(bool valid,string reason) {
        if(!valid)throw new RetryableOperationException(reason);
    }
    private static Scene EmptyCube(GameRobot robot,Point c) {
        robot.token.ThrowIfCancellationRequested();
        Scene s=robot.See();
        Require(Ready(robot,s,c) && !robot.session.CubeReturnPending && !CubeModeMenu.IsOpen(s),
                "魔方页面已变化或有待核对操作，未切换。");
        for(int i=0;i<9;i++)
            Require(Recognition.EmptyMaterial(s.Frame,Scene.Material(c,i)),"魔方有物品，未切换类别。");
        return s;
    }
    private static void ClickSetting(GameRobot robot,Point c,Point button,Func<Scene,bool> valid,bool park=true) {
        robot.Click(button,false,delegate {
            Scene frame=null;
            for(int i=0;i<3;i++) {
                frame=EmptyCube(robot,c);
                if(valid(frame))return true;
                if(i<2)robot.Wait(90);
            }
            robot.SaveCubeRejection(frame);
            string step=button.X==c.X+162 ? "打开类别菜单" : button.X==c.X+66 ? "切换仓库来源" :
                button.Y==c.Y+377 ? "选择饰品" : "选择材料";
            throw new RetryableOperationException(step+"前未通过复核，未点击。");
        },beforeMove:false,parkAfter:park);
    }
    private static bool AccessoryIcon(Scene s,Point c) {
        // Core of the blue gem and gold ring, excluding the changing button background.
        ulong icon=s.Frame.Hash(new Rectangle(c.X+53,c.Y+287,10,9));
        return icon==13877525371352438139UL || icon==6973458553130667547UL;
    }
    private static bool AccessoryRow(Scene s,Point c) {
        if(!MenuOpen(s,c))return false;
        ulong row=s.Frame.Hash(new Rectangle(c.X+84,c.Y+368,48,18));
        return row==12729366724882357913UL || row==3856587428266491490UL;
    }
    internal static bool AccessoryReady(GameRobot robot,Scene s,Point c) {
        return s!=null && s.Cube==c && robot.vision.Synthesis.Matches(s.Frame,c.X+72,c.Y+59) &&
            !CubeModeMenu.IsOpen(s) && !MenuOpen(s,c) && AccessoryIcon(s,c) &&
            WarehouseChoice.BackpackOnly(s.Frame,c,robot.vision.Unchecked);
    }
    internal static void ConfigureAccessories(GameRobot robot) {
        Point? cube=robot.See().Cube;
        Require(cube.HasValue,"饰品合成前未定位到魔方。");
        Point c=cube.Value;
        Scene s=EmptyCube(robot,c);
        if(AccessoryReady(robot,s,c))return;
        Point arrow=new Point(c.X+162,c.Y+291);
        if(AccessoryIcon(s,c) && MenuOpen(s,c)) {
            ClickSetting(robot,c,arrow,f=>MenuOpen(f,c) && AccessoryIcon(f,c));
        } else {
            Require(robot.vision.IsEquipment(s.Frame,c),"未确认装备类别，暂不切换饰品。");
            if(!MenuOpen(s,c)) {
                Require(WarehouseChoice.BackpackOnly(s.Frame,c,robot.vision.Unchecked),"饰品合成仅使用背包。");
                ClickSetting(robot,c,arrow,f=>!MenuOpen(f,c) && robot.vision.IsEquipment(f.Frame,c) &&
                    WarehouseChoice.BackpackOnly(f.Frame,c,robot.vision.Unchecked),false);
                robot.Wait(180);
                s=EmptyCube(robot,c);
            }
            Require(AccessoryRow(s,c),"未读清饰品菜单，未选择类别。");
            ClickSetting(robot,c,new Point(c.X+105,c.Y+377),f=>AccessoryRow(f,c) && robot.vision.IsEquipment(f.Frame,c));
        }
        for(int i=0;i<12;i++) {
            if(AccessoryReady(robot,EmptyCube(robot,c),c))return;
            robot.Wait(100);
        }
        throw new RetryableOperationException("未确认饰品和仅背包来源，未自动填充。");
    }
    internal static void ConfigureMaterials(GameRobot robot) {
        robot.token.ThrowIfCancellationRequested();
        Point? cube=robot.See().Cube;
        Require(cube.HasValue,"材料合成前未定位到魔方。");
        Point c=cube.Value;
        Scene s=EmptyCube(robot,c);
        Point arrow=new Point(c.X+162,c.Y+291);
        if(!IsMaterialIcon(s.Frame,c)) {
            Require(robot.vision.IsEquipment(s.Frame,c),"未确认当前魔方类别，暂不切换材料。");
            if(!MenuOpen(s,c)) {
                ClickSetting(robot,c,arrow,f=>!MenuOpen(f,c) && robot.vision.IsEquipment(f.Frame,c),false);
                robot.Wait(180);
                s=EmptyCube(robot,c);
            }
            Require(MaterialRow(s,c),"未读清材料菜单，未选择类别。");
            ClickSetting(robot,c,new Point(c.X+105,c.Y+351),f=>MaterialRow(f,c) && robot.vision.IsEquipment(f.Frame,c));
        } else if(MenuOpen(s,c)) {
            ClickSetting(robot,c,arrow,f=>MenuOpen(f,c) && IsMaterialIcon(f.Frame,c));
        }
        bool switched=false;
        for(int i=0;i<15;i++) {
            s=EmptyCube(robot,c);
            if(MaterialReady(robot,s,c))return;
            if(!switched && !MenuOpen(s,c) && IsMaterialIcon(s.Frame,c) &&
                WarehouseChoice.BackpackOnly(s.Frame,c,robot.vision.Unchecked)) {
                // The source tooltip covers the bottom of the ingot. Its top
                // three rows remain visible. Require the full icon again after parking.
                ClickSetting(robot,c,new Point(c.X+66,c.Y+329),f=>!MenuOpen(f,c) &&
                    IngotUnderTooltip(f.Frame,c) &&
                    WarehouseChoice.BackpackOnly(f.Frame,c,robot.vision.Unchecked));
                switched=true;
            }
            robot.Wait(100);
        }
        throw new RetryableOperationException("未确认材料类别及背包和仓库来源，未自动填充。");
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
