// swift Art/Design/Q2EntranceArt.swift 1.7/Textures/Volun/Q2Entrance
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

let output = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)
let ink = 0x211a18, wood = 0x865633, gold = 0xd7a656
func color(_ rgb: Int) -> CGColor {
    CGColor(red: CGFloat(rgb >> 16)/255, green: CGFloat(rgb >> 8 & 255)/255,
            blue: CGFloat(rgb & 255)/255, alpha: 1)
}

func draw(_ name: String) {
    let booth = name.hasPrefix("Booth")
    let height = booth ? 256 : 128
    let c = CGContext(data:nil, width:128, height:height, bitsPerComponent:8, bytesPerRow:512,
                      space: CGColorSpace(name:CGColorSpace.sRGB)!, bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.translateBy(x:0, y:CGFloat(height))
    c.scaleBy(x:1, y:-1)
    c.setLineJoin(.round)
    c.setLineCap(.round)
    func fill(_ rgb:Int,_ width:CGFloat) {
        c.setFillColor(color(rgb))
        c.setStrokeColor(color(ink))
        c.setLineWidth(width)
        c.drawPath(using: width > 0 ? .fillStroke : .fill)
    }
    func panel(_ x:CGFloat,_ y:CGFloat,_ w:CGFloat,_ h:CGFloat,_ rgb:Int,_ width:CGFloat=3) {
        c.addRect(CGRect(x:x,y:y,width:w,height:h))
        fill(rgb,width)
    }
    func shape(_ p:[(CGFloat,CGFloat)],_ rgb:Int,_ width:CGFloat=0) {
        c.addLines(between:p.map {CGPoint(x:$0.0,y:$0.1)})
        c.closePath()
        fill(rgb,width)
    }
    if booth {
        panel(6,57,116,191,0x57341e,6)
        panel(19,65,90,163,0x16171a)
        if name=="Booth" {
            for i in 0..<6 {
                let x=20+CGFloat(i)*15
                shape([(x,71),(x+15,71),(x+15,203),(x+7,207),(x,203)],i%2==0 ? 0x843229 : 0x9b4538,2)
                shape([(x+2,97),(x+7,93),(x+5,192)],0xc2624b)
            }
            panel(17,211,95,23,wood)
            shape([(41,228),(61,218),(86,215),(72,222),(80,222),(58,228)],0xffd991,1.5)
        } else {
            panel(19,74,90,45,0x843229)
            for y:CGFloat in [142,162,186,214] {
                panel(20,y,88,6,0x4c413a,2)
            }
        }
        for x:CGFloat in [8,106] {
            panel(x,57,14,182,wood)
            panel(x+3,70,4,133,0xb98651,0)
            panel(x-3,87,20,10,gold)
            panel(x-3,212,20,23,wood)
            panel(x-4,209,22,8,gold)
        }
        panel(5,233,118,15,wood,5)
        panel(9,235,110,4,0xc68f59,0)
        shape([(3,57),(64,6),(125,57),(125,72),(3,72)],0x644025,6)
        shape([(7,55),(64,9),(121,55),(117,61),(64,22),(11,61)],gold,2)
        shape([(33,45),(57,52),(64,43),(71,52),(95,45),(84,55),(76,54),(69,61),(59,61),(52,54),(44,55)],0xf3ca84,2)
        shape([(14,70),(114,70),(114,111),(87,90),(64,80),(41,90),(14,111)],0x996338,3)
        shape([(15,104),(40,85),(64,75),(88,85),(113,104),(113,110),(87,91),(64,82),(41,91),(15,110)],gold)
        panel(4,60,120,12,wood,4)
        panel(7,61,114,4,0xd7a360,0)
    } else {
        panel(6,8,116,112,0x604a36,6)
        panel(15,17,98,94,0x1c1b1b,4)
        if name=="Hatch" {
            for x:CGFloat in [34,84] { panel(x,18,10,92,0x9e8563) }
            for y:CGFloat in [29,52,75,98] { panel(36,y,56,8,0xccaf85) }
        } else {
            for i in 0..<4 {
                let x=CGFloat(10+i*27)
                let y:CGFloat=[61,40,57,85][i]
                shape([(x,11),(x+27,11),(x+27,y),(x+17,y-13),(x+9,y+6),(x+3,y-7),(x,y)],wood,3)
                panel(x+5,17,3,y-29,0xab7952,0)
            }
            shape([(6,99),(46,86),(38,100),(72,88),(117,96),(117,115),(9,115)],wood,3)
            for x:CGFloat in [23,88] {
                panel(x,8,16,25,0x768183)
                panel(x-2,12,20,9,0xb1b7a9)
            }
        }
    }
    let dest = CGImageDestinationCreateWithURL(output.appendingPathComponent(name+".png") as CFURL, UTType.png.identifier as CFString,1,nil)!
    CGImageDestinationAddImage(dest,c.makeImage()!,nil)
    precondition(CGImageDestinationFinalize(dest))
}
for name in ["Booth","BoothOpen","Hatch","Hinges"] { draw(name) }
