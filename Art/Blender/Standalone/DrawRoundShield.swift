// macOS: swift DrawRoundShield.swift <output directory>
// Hand-drawn vector cels. The .blend supplies pose references only, never image pixels.
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

let out = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
let ink = 0x171315, rim = 0x554e50, plate = 0xded4d0, shade = 0xb9adaa
let paint = 0xf4b937, bolt = 0xeee5df, grip = 0x443c3b
func color(_ rgb: Int) -> CGColor {
    CGColor(red: CGFloat(rgb >> 16)/255, green: CGFloat(rgb >> 8 & 255)/255,
            blue: CGFloat(rgb & 255)/255, alpha: 1)
}

func draw(_ state: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat,
          back: Bool = false, hand: CGFloat = 0, scale: CGFloat = 1) {
    let c = CGContext(data: nil, width: 512, height: 512, bitsPerComponent: 8,
        bytesPerRow: 2048, space: CGColorSpace(name: CGColorSpace.sRGB)!,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.translateBy(x: x, y: 512-y)
    c.scaleBy(x: scale, y: -scale)
    c.setLineJoin(.round)
    c.setLineCap(.round)
    c.setStrokeColor(color(ink))
    func finish(_ fill: Int, _ line: CGFloat) {
        c.setFillColor(color(fill))
        c.setLineWidth(line)
        c.drawPath(using: line > 0 ? .fillStroke : .fill)
    }
    func ellipse(_ a: CGFloat, _ b: CGFloat, _ rx: CGFloat, _ ry: CGFloat,
                 _ fill: Int, _ line: CGFloat = 0) {
        c.addEllipse(in: CGRect(x: a-rx, y: b-ry, width: 2*rx, height: 2*ry))
        finish(fill,line)
    }
    func panel(_ a: CGFloat, _ b: CGFloat, _ width: CGFloat, _ height: CGFloat,
               _ fill: Int, _ line: CGFloat = 3) {
        c.addPath(CGPath(roundedRect: CGRect(x: a-width/2, y: b-height/2, width: width, height: height),
                         cornerWidth: 3, cornerHeight: 3, transform: nil))
        finish(fill,line)
    }
    func polygon(_ p: [(CGFloat, CGFloat)], _ fill: Int) {
        c.addLines(between: p.map {CGPoint(x:$0.0,y:$0.1)})
        c.closePath()
        finish(fill,0)
    }
    func handle() {
        for z: CGFloat in [-23,23] {
            panel(hand/2,z,abs(hand)+20,13,rim)
        }
        panel(hand,0,15,56,grip,4)
        for z: CGFloat in [-13,0,13] {panel(hand,z,11,3,0x9b8880,0)}
    }
    if !back && hand != 0 { handle() }
    // Thin silhouette. Keep line weights independent of foreshortening.
    ellipse(0,0,w,78,rim,5)
    let inner = w*0.835
    if back {
        ellipse(0,0,inner,65,0x8d8280,3)
        for z: CGFloat in [-1,1] {
            panel(0,z*28,w*1.08,13,rim,2.5)
            for k: CGFloat in [-1,1] {ellipse(k*w*0.41,z*28,3.1,3.1,bolt,1.7)}
        }
        handle()
    } else {
        ellipse(0,0,inner,65,plate)
        c.saveGState()
        c.addEllipse(in:CGRect(x:-inner,y:-65,width:2*inner,height:130))
        c.clip()
        c.scaleBy(x:inner/65,y:1)
        polygon([(-71,10),(-38,38),(16,45),(63,24),(70,74),(-70,74)],shade)
        polygon([(-68,-24),(-65,-20),(-12,-2),(-10,-5)],rim)
        polygon([(9,2),(68,20),(66,24),(11,6)],rim)
        for a: CGFloat in [-13,4] {
            polygon([(a+25,-70),(a+36,-70),(a-14,70),(a-25,70)],paint)
        }
        polygon([(8,46),(17,39),(15,45)],shade)
        polygon([(-48,-8),(-34,-14),(-38,-9)],shade)
        c.restoreGState()
        c.addEllipse(in:CGRect(x:-inner,y:-65,width:2*inner,height:130))
        c.setLineWidth(3.3)
        c.strokePath()
        // Flat centre plate and bolts, no spherical highlights or bevels.
        ellipse(0,0,w*0.32,25,0x797073,3.6)
        ellipse(0,0,w*0.226,17.5,plate,2.6)
        for i in 0..<8 {
            let a = CGFloat(i) * .pi/4
            ellipse(cos(a)*w*0.916,sin(a)*71.5,max(2.2,w*0.050),4.0,bolt,1.9)
        }
    }
    let suffix = state.isEmpty ? "" : "_"+state
    let url = out.appendingPathComponent("ScrapRoundShield"+suffix+".png")
    let file = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString,1,nil)!
    CGImageDestinationAddImage(file,c.makeImage()!,nil)
    precondition(CGImageDestinationFinalize(file))
}

// Shoulder to grip to rim. Ready faces out from the left flank.
draw("Holding_south",328,282,74)
draw("Holding_east",348,283,32,hand:-38)
draw("Holding_north",184,282,74,back:true,hand:15)
draw("Ready_south",351,292,38,hand:-45)
draw("Ready_east",296,293,70,back:true,hand:-14)
draw("Ready_north",161,292,38,back:true,hand:41)
draw("Disabled_south",256,270,78,back:true)
draw("Disabled_east",182,270,24,back:true,hand:31)
draw("Disabled_north",256,255,78)
draw("",256,256,78,scale:2.55)
