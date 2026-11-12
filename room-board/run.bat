@echo off
rem Casa Lili room board. Needs Java 11+ (Java 21 is fine). Opens on http://localhost:8080
cd /d "%~dp0"
set JAR=sqlite-jdbc.jar
set SHA1=6840edacf0868e0466a05bfbb29aaa4916f15869
if not exist %JAR% (
  echo Downloading the SQLite driver, one time, 13 MB...
  curl -fL -o %JAR% https://repo1.maven.org/maven2/org/xerial/sqlite-jdbc/3.46.1.3/sqlite-jdbc-3.46.1.3.jar || exit /b 1
)
for /f "skip=1 tokens=*" %%h in ('certutil -hashfile %JAR% SHA1') do (
  if not defined GOT set GOT=%%h
)
if /i not "%GOT: =%"=="%SHA1%" (
  echo Driver checksum mismatch, deleting.
  del %JAR%
  exit /b 1
)
java -cp %JAR% HotelBoard.java
pause
