#!/bin/sh
# Casa Lili room board. Needs Java 11+ (Java 21 is fine). Opens on http://localhost:8080
cd "$(dirname "$0")"
JAR=sqlite-jdbc.jar
SHA1=6840edacf0868e0466a05bfbb29aaa4916f15869
if [ ! -f "$JAR" ]; then
  echo "Downloading the SQLite driver (one time, 13 MB)..."
  curl -fL -o "$JAR" https://repo1.maven.org/maven2/org/xerial/sqlite-jdbc/3.46.1.3/sqlite-jdbc-3.46.1.3.jar || exit 1
fi
echo "$SHA1  $JAR" | sha1sum -c - || { echo "Driver checksum mismatch, deleting."; rm -f "$JAR"; exit 1; }
exec java -cp "$JAR" HotelBoard.java
