using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

public sealed class CorrosionReceipt
{
    private readonly Point anchor;
    private readonly int before, expected;
    public int PreviewDelta { get { return expected - before; } }
    private DateTime submittedAt, lastSeen, idleSince;
    private int idleSamples, lastBalance = -1;
    private bool interrupted, conflictingBalance, retired;

    private CorrosionReceipt(Point anchor, int before, int expected)
    {
        this.anchor = anchor;
        this.before = before;
        this.expected = expected;
    }

    public static CorrosionReceipt Prepare(string preview, int balance, Point? cube)
    {
        int delta = PreviewGain(preview);
        if (!cube.HasValue || balance < 0 || delta <= 0 || delta > Int32.MaxValue - balance) return null;
        return new CorrosionReceipt(cube.Value, balance, balance + delta);
    }

    private static int PreviewGain(string preview)
    {
        string compact = Regex.Replace(preview ?? "", @"\s+", "");
        var gain = Regex.Match(compact, @"腐蚀发动时获得污染度[:：]([0-9]+(?:\.[0-9]+)?)(?![0-9.,])");
        decimal delta;
        return gain.Success && Decimal.TryParse(gain.Groups[1].Value, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out delta) && delta > 0 && delta == Decimal.Truncate(delta) &&
            delta <= Int32.MaxValue ? (int)delta : -1;
    }

    public static string PrecheckFailure(string preview, int balance, Point? cube, byte[] bgra, int width, int height)
    {
        int delta = PreviewGain(preview);
        string raw = Regex.Replace(preview ?? "", @"\s+", " ").Trim();
        if (raw.Length > 120) raw = raw.Substring(0,120);
        string message = "腐蚀未提交，将退回装备。当前污染度 " + (balance < 0 ? "未读清" : balance.ToString()) +
            "；本笔预览 " + (delta < 0 ? "未读清" : "+" + delta) + "；预览原文「" +
            (raw.Length == 0 ? "空" : raw) + "」。";
        return WithPanelImage(message, "最近腐蚀预检失败.png", cube, bgra, width, height);
    }

    // Always save the sampled panel from the frame that caused the decision.
    private static string WithPanelImage(string message, string name, Point? cube, byte[] bgra, int width, int height)
    {
        if (!cube.HasValue || bgra == null || width <= 0 || height <= 0 || (long)width*height*4 != bgra.LongLength)
            return message;
        var area = Rectangle.Intersect(new Rectangle(0, 0, width, height),
            new Rectangle(cube.Value.X, cube.Value.Y-21, 316, 458));
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return message;
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
        string temp = path + ".tmp";
        try
        {
            using (var crop = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            {
                BitmapData data = crop.LockBits(new Rectangle(Point.Empty, crop.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (int y=0; y<area.Height; y++)
                        Marshal.Copy(bgra, 4*((area.Y+y)*width+area.X), IntPtr.Add(data.Scan0,y*data.Stride), area.Width*4);
                }
                finally { crop.UnlockBits(data); }
                crop.Save(temp, ImageFormat.Png);
            }
            if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            return message + " 同帧魔方区域已存至 " + name + "。";
        }
        catch (IOException) { return message + " 同帧图暂时无法写入。"; }
        catch (UnauthorizedAccessException) { return message + " 同帧图没有写入权限。"; }
        catch (ExternalException) { return message + " 同帧图编码失败。"; }
    }

    public bool Match(DateTime submitted, DateTime now, bool isCorrosion, Point? cube, bool idle, int balance)
    {
        if (retired) return false;
        DateTime previous = lastSeen == default(DateTime) ? submitted : lastSeen;
        string problem = null;
        if (interrupted) problem = "这笔的观察此前已经中断";
        else if (!cube.HasValue) problem = "当前帧未找到魔方面板";
        else if (cube.Value != anchor) problem = "魔方位置从 " + anchor + " 变为 " + cube.Value;
        else if (!isCorrosion) problem = "魔方仍在原位，当前帧未确认腐蚀页";
        else if (now < previous || now - previous > TimeSpan.FromSeconds(5))
            problem = "两次观察间隔异常（" + (now-previous).TotalMilliseconds.ToString("F0",CultureInfo.InvariantCulture) + " 毫秒）";
        if (problem != null)
        {
            interrupted = true;
            throw new InvalidOperationException(PendingMessage(problem));
        }
        if (lastSeen == default(DateTime)) submittedAt = submitted;
        lastSeen = now;
        if (!idle)
        {
            idleSamples = 0;
            idleSince = default(DateTime);
            return false;
        }
        if (idleSamples++ == 0) idleSince = now;
        if (balance >= 0)
        {
            lastBalance = balance;
            if (balance < before) conflictingBalance = true;
        }
        // The game awards pollution during ordinary play too. A larger total
        // is compatible with a batch, but cannot establish the item count.
        return !conflictingBalance && balance >= expected;
    }

    public static bool PreviouslyUnverified(HashSet<ulong> batches, ulong hash)
    {
        return batches != null && batches.Contains(hash);
    }

    // Called only at the observation deadline. The caller clears its pending
    // attempt only after this method has verified the final idle window.
    public string FinishUnverified(DateTime now, int count, ulong hash, ref HashSet<ulong> batches,
                                   ref int unverifiedCount, int occupied, byte[] bgra, int width, int height)
    {
        string evidence = "提交前 " + before + "，预计 " + expected + "，最近读到的污染度 " +
            (lastBalance < 0 ? "未读清" : lastBalance.ToString(CultureInfo.InvariantCulture)) +
            "；末帧识别到 " + occupied + " 个占用槽，连续有效空闲帧 " + idleSamples;
        bool fresh = now >= lastSeen && now - lastSeen <= TimeSpan.FromSeconds(5);
        if (interrupted || occupied != 0 || !fresh || now - submittedAt < TimeSpan.FromSeconds(45) || idleSamples < 3 ||
            lastSeen - idleSince < TimeSpan.FromSeconds(3))
        {
            string reason = "45 秒内未能证明原腐蚀页的槽位已稳定清空（" + evidence + "）";
            throw new InvalidOperationException(WithPanelImage(PendingMessage(reason),
                "最近腐蚀复核超时.png", anchor, bgra, width, height));
        }
        if (retired) throw new InvalidOperationException("本笔未核实记录已经结案。");
        if (batches == null) batches = new HashSet<ulong>();
        batches.Add(hash);
        retired = true;
        unverifiedCount++;
        string message = "腐蚀结果未核实：" + count + " 件装备（" + evidence +
            "）。原腐蚀页的槽位已稳定清空，背包与污染度未能同时核实。本次共 " + unverifiedCount +
            " 批未核实。本笔未计入消耗，继续开箱并重新扫描背包。";
        return WithPanelImage(message, "最近腐蚀复核超时.png", anchor, bgra, width, height);
    }

    public bool MatchInFrame(DateTime submitted, DateTime now, bool isCorrosion, Point? cube,
                             bool eligibleIdle, int balance, byte[] bgra, int width, int height)
    {
        try { return Match(submitted, now, isCorrosion, cube, eligibleIdle, balance); }
        catch (InvalidOperationException error)
        {
            string message = WithPanelImage(error.Message, "最近腐蚀复核中断.png", anchor, bgra, width, height);
            throw new InvalidOperationException(message, error);
        }
    }

    public bool StartsAt(int balance) { return balance == before; }

    public static string AppendConfirmed(string message, CorrosionReceipt receipt)
    {
        return message + " 本批预览 +" + (receipt.expected - receipt.before) +
            "，总污染度 " + receipt.before + " → " + receipt.lastBalance +
            "。总值可能包含关卡收益，仅累计本批核实的件数和预览值。";
    }

    public string PendingMessage(string reason)
    {
        return reason + "。这笔已提交，请核对魔方和背包（提交前污染度 " + before + "，本批预览 +" + (expected - before) +
            "）。本笔未计数，未再次提交；已暂停。";
    }
}
