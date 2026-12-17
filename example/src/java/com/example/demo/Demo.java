package com.example.demo;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import org.slf4j.LoggerFactory;

public class Demo {
    public static void main(String[] args) throws Exception {
        var logger = LoggerFactory.getLogger(Demo.class);
        logger.info("Hello from SLF4J!");
        System.out.println("Hello World!");
        System.out.println(Foo.hello());
        System.out.println(new Foo.Inner().message());
        System.out.println("Args: " + Arrays.toString(args));

        try (var stream = Demo.class.getResourceAsStream("/hello.txt")) {
            if (stream != null) {
                var reader = new BufferedReader(new InputStreamReader(stream, StandardCharsets.UTF_8));
                System.out.println("Resource: " + reader.readLine());
            }
        }
    }
}
