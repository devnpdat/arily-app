import Flutter
import UIKit
import XCTest
import integration_test

/// Chạy integration_test của Flutter qua XCTest (cáp USB), không cần Mac dò thấy
/// iPhone qua mạng (mDNS hay bị VPN / mạng công ty chặn). Cách chạy: xem mobile/integration_test/README.md.
class RunnerTests: XCTestCase {

  func testFlutterIntegrationTests() {
    let runner = FLTIntegrationTestRunner()
    var failures: [String] = []
    var count = 0
    runner.testIntegrationTest { selector, success, message in
      count += 1
      let name = NSStringFromSelector(selector)
      print("[integration_test] \(success ? "PASS" : "FAIL") \(name)")
      if !success { failures.append("\(name): \(message ?? "")") }
    }
    XCTAssertGreaterThan(count, 0, "Không có test Dart nào chạy")
    XCTAssertTrue(failures.isEmpty, failures.joined(separator: "\n"))
  }
}
