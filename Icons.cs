// ChargeBar — GPL-3.0-or-later
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace ChargeBar {
    // Both the preview and the taskbar use this layout. One coordinate unit
    // corresponds to a logical screen pixel in a 32-unit Smooth tray button.
    internal static class Icons {
        internal const int DefaultIcon=16,DefaultText=9,MinIcon=10,MaxIcon=19,MinText=7,MaxText=12;
        internal static int IconSize=Preferences.ReadSize("IconSize",DefaultIcon,MinIcon,MaxIcon);
        internal static int TextSize=Preferences.ReadSize("TextSize",DefaultText,MinText,MaxText);
        static void Outline(Graphics g,Pen pen,float x,float y,float w,float h,float r){
            using(var path=new GraphicsPath()){
                path.AddArc(x,y,r,r,180,90);
                path.AddArc(x+w-r,y,r,r,270,90);
                path.AddArc(x+w-r,y+h-r,r,r,0,90);
                path.AddArc(x,y+h-r,r,r,90,90);
                path.CloseFigure();
                g.DrawPath(pen,path);
            }
        }
        static void Pod(Graphics g,Pen p,bool right){
            var state=g.Save();
            if(right){g.TranslateTransform(20,0);g.ScaleTransform(-1,1);}
            using(var line=new GraphicsPath()){
                line.StartFigure();
                line.AddBezier(6.3f,5.1f,6.3f,2.1f,9.3f,1,12.2f,1.2f);
                line.AddBezier(12.2f,1.2f,15.1f,1.2f,16.4f,2.6f,16.2f,5.3f);
                line.AddBezier(16.2f,5.3f,16.2f,8.6f,13.2f,10.1f,10.8f,9.2f);
                line.AddLine(10.8f,9.2f,9.5f,17.5f);
                line.AddBezier(9.5f,17.5f,9.2f,19.4f,5.2f,19.1f,5.6f,16.9f);
                line.AddLine(5.6f,16.9f,6.6f,7.4f);
                line.AddLine(6.6f,7.4f,6.3f,5.1f);
                line.CloseFigure();
                g.DrawPath(p,line);
            }
            g.DrawLine(p,13.1f,3.7f,13.1f,6.3f);
            g.DrawLine(p,6.6f,15.6f,8.7f,15.9f);
            g.Restore(state);
        }
        static void Glyph(Graphics g,string shape,float size,float top,bool charging){
            var state=g.Save();
            g.TranslateTransform((32-size)/2,top);
            g.ScaleTransform(size/20f,size/20f);
            using(var p=new Pen(Color.White,Math.Max(1.48f,20.0f/size))){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(shape){
                    case "mouse":
                        Outline(g,p,3.8f,1,12.4f,18,11);
                        g.DrawLine(p,10,4.1f,10,8.2f);
                        break;
                    case "left":case "right":Pod(g,p,shape=="right");break;
                    case "case":
                        Outline(g,p,1,3,18,14,6.5f);
                        g.DrawLine(p,1.5f,8,18.5f,8);g.FillEllipse(Brushes.White,9,11,2,2);break;
                    case "keyboard":
                        Outline(g,p,.9f,3.5f,18.2f,13,3);
                        for(int r=0;r<2;r++)for(int k=0;k<4;k++)g.FillRectangle(Brushes.White,3.2f+k*4,6+r*3.4f,1.8f,1.7f);
                        g.DrawLine(p,6,13.6f,14,13.6f);break;
                    case "phone":
                        Outline(g,p,4,1,12,18,4);g.DrawLine(p,9,16,11,16);break;
                    case "gamepad":
                        using(var line=new GraphicsPath()){
                            line.AddBezier(1,13,2,1,3,4,10,4);
                            line.AddBezier(10,4,17,4,18,1,19,13);
                            line.AddBezier(19,13,20,20,16,17,13,13);
                            line.AddLine(13,13,7,13);
                            line.AddBezier(7,13,4,17,0,20,1,13);
                            g.DrawPath(p,line);
                        }
                        g.DrawLine(p,4.2f,8.5f,7.8f,8.5f);
                        g.DrawLine(p,6,6.7f,6,10.3f);
                        g.FillEllipse(Brushes.White,13.9f,6.5f,2,2);
                        g.FillEllipse(Brushes.White,11.5f,9,2,2);break;
                    case "headset":
                        g.DrawArc(p,2,1.7f,16,16,180,180);
                        Outline(g,p,1.8f,9.4f,4.6f,8.8f,3);
                        Outline(g,p,13.6f,9.4f,4.6f,8.8f,3);break;
                    default:
                        Outline(g,p,1,5,16.5f,10,3);g.DrawLine(p,19,8.5f,19,11.5f);
                        g.FillRectangle(Brushes.White,3.4f,7.6f,8.6f,4.8f);break;
                }
            }
            g.Restore(state);
            if(charging){
                float x=16+size/2+1,y=top+size*.27f;
                g.FillPolygon(Brushes.White,new PointF[]{new PointF(x+2,y),new PointF(x-1,y+4.4f),new PointF(x+.7f,y+4.4f),new PointF(x,y+8),new PointF(x+3.3f,y+2.9f),new PointF(x+1.5f,y+2.9f)});
            }
        }
        static void Level(Graphics g,Badge b,float top,int height){
            string s=b.Percent.ToString(CultureInfo.InvariantCulture)+(Features.Current.Sign?"%":"");
            using(var path=new GraphicsPath())
            using(var family=new FontFamily("Segoe UI"))
            using(var m=new Matrix())
            using(var ink=new SolidBrush(ColorTranslator.FromHtml(b.Color))){
                path.AddString(s,family,(int)(height<9?FontStyle.Bold:FontStyle.Regular),72,PointF.Empty,StringFormat.GenericTypographic);
                var box=path.GetBounds();
                float width=Math.Min(Features.Current.Spacing?Math.Min(28,Features.Current.Step-2):28,height*box.Width/box.Height);
                m.Translate((32-width)/2,top);
                m.Scale(width/box.Width,height/box.Height);
                m.Translate(-box.X,-box.Y);
                path.Transform(m);g.FillPath(ink,path);
            }
        }
        internal static Bitmap Draw(Badge b,int pixels,int alpha=255){
            var img=new Bitmap(pixels,pixels,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(img)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;
                g.ScaleTransform(pixels/32f,pixels/32f);
                int height=b.Numbered?TextSize:2;
                int space=b.Numbered?Math.Min(2,32-IconSize-height):3;
                int y=(int)Math.Floor((32-IconSize-height-space)*.5);
                if(alpha==255)Glyph(g,b.Shape,IconSize,y,b.Charging);
                else {
                    using(var layer=new Bitmap(pixels,pixels,PixelFormat.Format32bppPArgb))
                    using(var ink=Graphics.FromImage(layer))
                    using(var style=new ImageAttributes()){
                        ink.SmoothingMode=g.SmoothingMode;ink.PixelOffsetMode=g.PixelOffsetMode;
                        ink.ScaleTransform(pixels/32f,pixels/32f);
                        Glyph(ink,b.Shape,IconSize,y,b.Charging);
                        style.SetColorMatrix(new ColorMatrix{Matrix33=alpha/255f});
                        var state=g.Save();g.ResetTransform();
                        g.DrawImage(layer,new Rectangle(0,0,pixels,pixels),0,0,pixels,pixels,GraphicsUnit.Pixel,style);
                        g.Restore(state);
                    }
                }
                if(b.Numbered)Level(g,b,y+IconSize+space,height);
                else {
                    using(var track=new SolidBrush(Color.FromArgb(65,255,255,255)))g.FillRectangle(track,6,y+IconSize+space,20,2);
                    if(b.Percent>0)g.FillRectangle(Brushes.White,6,y+IconSize+space,Math.Max(1,20*b.Percent/100f),2);
                }
            }
            return img;
        }
    }
}
